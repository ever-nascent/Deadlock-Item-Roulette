namespace ItemRoulette.Tests;

/// <summary>A player whose souls and items are plain numbers, with switches for everything that can go wrong.</summary>
public sealed class FakePlayer : IPlayer
{
    public int Slot { get; init; }
    public bool HasHero { get; set; } = true;
    public string Hero { get; set; } = "hero_haze";
    public int Souls { get; set; } = 100_000;
    public bool AtShop { get; set; } = true;
    public HashSet<string> Owned { get; } = [];
    public IReadOnlyCollection<string> Items => Owned;
    public int ItemSlots { get; set; } = 9;
    public int[] Fits { get; set; } = [0, 1, 3];
    public bool GameRefusesItems { get; set; }
    public HashSet<int> RefusedAbilities { get; } = [];
    public List<(string Item, bool Corrupted, int? Ability)> Given { get; } = [];

    public IReadOnlyList<int> AbilitiesFor(string item) => Fits;
    public bool TrySpend(int souls) { if (Souls < souls) return false; Souls -= souls; return true; }
    public void Refund(int souls) => Souls += souls;
    public bool Give(string item, bool corrupted, int? ability)
    {
        if (GameRefusesItems || !HasHero || Owned.Count >= ItemSlots || ability is { } a && RefusedAbilities.Contains(a) || !Owned.Add(item)) return false;
        Given.Add((item, corrupted, ability));
        return true;
    }
    public bool Remove(string item) => Owned.Remove(item);
}
