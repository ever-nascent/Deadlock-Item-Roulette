using System.Security.Cryptography;

namespace ItemRoulette;

/// <summary>What the machine needs from a player. The game version is GamePlayer; tests use a fake.</summary>
public interface IPlayer
{
    int Slot { get; }
    /// <summary>False while the player has no hero in the world (joining, switching hero).</summary>
    bool HasHero { get; }
    string Hero { get; }
    int Souls { get; }
    bool AtShop { get; }
    IReadOnlyCollection<string> Items { get; }
    int ItemSlots { get; }
    /// <summary>Which of the hero's abilities (0-3) this item can be imbued into.</summary>
    IReadOnlyList<int> AbilitiesFor(string item);
    /// <summary>Takes exactly this many souls, or none and returns false.</summary>
    bool TrySpend(int souls);
    void Refund(int souls);
    bool Give(string item, bool corrupted, int? ability);
    bool Remove(string item);
}

public enum Phase { Idle, Spinning, ChoosingAbility }

public enum Block { None, Busy, NoHero, NotAtShop, SlotsFull, SoldOut, NotEnoughSouls }

/// <summary>Why an item in the pool can't come up for this player right now.</summary>
public enum Excluded { No, Owned, NotForHero, ActivesFull, NoAbility }

public enum Outcome { Nothing, Granted, ChooseAbility, Refunded, Waiting }

public sealed record Spin(int Id, PoolItem Item, bool Corrupted, int Price, IReadOnlyList<int> Abilities);

/// <summary>One player's machine.</summary>
public sealed class Session
{
    public Category Category = Category.Weapon;
    public int Tier = 1;
    public Phase Phase;
    /// <summary>The paid spin that has not been handed over yet.</summary>
    public Spin? Pending;
    /// <summary>The last spin the player received, shown on the sales slip.</summary>
    public Spin? Last;
    public bool LastRefunded;
    public int Spins;

    public int Price => Pool.Prices[Tier - 1];
}

public sealed record Rules(double CorruptedChance = 0.01, bool ForceCorrupted = false, bool RequireShop = true, int MaxActives = 4);

/// <summary>
/// The rules: who may spin, what can come up, and who pays what. Nothing in here trusts the client, and a spin that has
/// been paid for always ends in exactly one of two ways: the item is given, or the souls are returned.
/// </summary>
public sealed class Machine(Pool pool, Func<Rules> rules, Func<int, int>? random = null)
{
    private readonly Func<int, int> _random = random ?? RandomNumberGenerator.GetInt32;
    private int _nextId;

    public Pool Pool => pool;

    public Excluded Exclusion(IPlayer p, PoolItem item)
    {
        if (p.Items.Contains(item.Id)) return Excluded.Owned;
        if (item.DisabledOn.Contains(p.Hero)) return Excluded.NotForHero;
        if (item.Active && p.Items.Count(i => pool.Find(i)?.Active == true) >= rules().MaxActives) return Excluded.ActivesFull;
        if (item.Imbue && p.AbilitiesFor(item.Id).Count == 0) return Excluded.NoAbility;
        return Excluded.No;
    }

    public List<PoolItem> Eligible(IPlayer p, Category category, int tier) =>
        pool.Draw(category, tier).Where(i => Exclusion(p, i) == Excluded.No).ToList();

    public Block Check(IPlayer p, Session s)
    {
        if (s.Phase != Phase.Idle) return Block.Busy;
        if (!p.HasHero) return Block.NoHero;
        if (rules().RequireShop && !p.AtShop) return Block.NotAtShop;
        if (p.Items.Count >= p.ItemSlots) return Block.SlotsFull;
        if (Eligible(p, s.Category, s.Tier).Count == 0) return Block.SoldOut;
        if (p.Souls < s.Price) return Block.NotEnoughSouls;
        return Block.None;
    }

    public bool Select(Session s, Category category, int tier)
    {
        if (s.Phase != Phase.Idle || !Enum.IsDefined(category) || tier < 1 || tier > Pool.Prices.Length) return false;
        s.Category = category;
        s.Tier = tier;
        return true;
    }

    /// <summary>Takes the souls and decides the result. The reel afterwards is only for show.</summary>
    public Block Start(IPlayer p, Session s)
    {
        var block = Check(p, s);
        if (block != Block.None) return block;

        var eligible = Eligible(p, s.Category, s.Tier);
        if (!p.TrySpend(s.Price)) return Block.NotEnoughSouls;

        var item = eligible[_random(eligible.Count)];
        var r = rules();
        bool corrupted = item.Corruptible && (r.ForceCorrupted || _random(1_000_000) < (int)Math.Round(r.CorruptedChance * 1_000_000));
        s.Pending = new Spin(++_nextId, item, corrupted, s.Price, item.Imbue ? p.AbilitiesFor(item.Id) : []);
        s.Phase = Phase.Spinning;
        s.Spins++;
        return Block.None;
    }

    /// <summary>
    /// The reel stopped. Gives the item, or moves on to choosing an ability for an imbue item. A stale id does nothing.
    /// Waiting means the player has no hero right now: call again later.
    /// </summary>
    public Outcome Land(IPlayer p, Session s, int spinId)
    {
        if (s.Phase != Phase.Spinning || s.Pending is not { } spin || spin.Id != spinId) return Outcome.Nothing;
        if (!p.HasHero) return Outcome.Waiting;
        if (spin.Item.Imbue && spin.Abilities.Count > 1)
        {
            s.Phase = Phase.ChoosingAbility;
            return Outcome.ChooseAbility;
        }
        return Settle(p, s, spin, null);
    }

    public Outcome Choose(IPlayer p, Session s, int spinId, int ability)
    {
        if (s.Phase != Phase.ChoosingAbility || s.Pending is not { } spin || spin.Id != spinId) return Outcome.Nothing;
        if (!spin.Abilities.Contains(ability)) return Outcome.Nothing;
        return p.HasHero ? Settle(p, s, spin, ability) : Outcome.Waiting;
    }

    /// <summary>
    /// Hands over whatever has been paid for, now: the player closed the shop, ran out of time or is disconnecting.
    /// </summary>
    public Outcome Finish(IPlayer p, Session s)
    {
        if (s.Pending is not { } spin) return Outcome.Nothing;
        return p.HasHero ? Settle(p, s, spin, null) : Outcome.Waiting;
    }

    private Outcome Settle(IPlayer p, Session s, Spin spin, int? ability)
    {
        // Cleared first, so nothing that happens while the item is being given can hand it over twice.
        s.Pending = null;
        s.Phase = Phase.Idle;
        s.Last = spin;
        s.LastRefunded = false;

        if (spin.Item.Imbue)
        {
            // The chosen ability first, then any other that fits: a player never loses an item over a bad pairing.
            IEnumerable<int> order = p.AbilitiesFor(spin.Item.Id);
            if (ability is { } chosen) order = order.OrderByDescending(a => a == chosen);
            foreach (int slot in order.ToList())
                if (p.Give(spin.Item.Id, spin.Corrupted, slot)) return Outcome.Granted;
        }
        else if (p.Give(spin.Item.Id, spin.Corrupted, null)) return Outcome.Granted;

        s.LastRefunded = true;
        p.Refund(spin.Price);
        return Outcome.Refunded;
    }

    /// <summary>Throws an item away for nothing, to free its slot.</summary>
    public bool Scrap(IPlayer p, Session s, string item) =>
        s.Phase == Phase.Idle && p.HasHero && (!rules().RequireShop || p.AtShop)
        && pool.Find(item) != null && p.Items.Contains(item) && p.Remove(item);
}
