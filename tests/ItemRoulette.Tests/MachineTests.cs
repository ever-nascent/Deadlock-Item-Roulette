using Xunit;

namespace ItemRoulette.Tests;

public class MachineTests
{
    private static readonly Pool Pool = Pool.Load();
    private readonly FakePlayer _p = new();
    private readonly Session _s = new();
    private Rules _rules = new();

    private Machine M(Func<int, int>? random = null) => new(Pool, () => _rules, random);
    /// <summary>A machine that lands on a given item.</summary>
    private Machine Rigged(string id, bool corrupted = false)
    {
        var item = Pool.Find(id)!;
        _s.Category = item.Category;
        _s.Tier = item.Tier;
        bool first = true;
        return M(n =>
        {
            if (!first) return corrupted ? 0 : n - 1;
            first = false;
            return M().Eligible(_p, item.Category, item.Tier).IndexOf(item);
        });
    }
    private static readonly PoolItem AnyImbue = Pool.Items.First(i => i.Imbue);

    // ---- the pool ----

    [Fact]
    public void Pool_is_complete()
    {
        Assert.Equal(156, Pool.Items.Count);
        foreach (var c in Enum.GetValues<Category>())
            for (int t = 1; t <= 4; t++)
            {
                Assert.NotEmpty(Pool.Draw(c, t));
                Assert.All(Pool.Draw(c, t), i => Assert.Equal(Pool.Prices[t - 1], i.Cost));
            }
        Assert.All(Pool.Items, i => Assert.StartsWith("file://{images}/items/", i.Icon));
        Assert.All(Pool.Items, i => Assert.Equal(i.Tier >= 3, i.Corruptible));
        Assert.True(Pool.Abilities.Count > 100);
    }

    // ---- paying and receiving ----

    [Fact]
    public void Every_draw_costs_its_price_and_gives_one_item_from_it()
    {
        foreach (var c in Enum.GetValues<Category>())
            for (int t = 1; t <= 4; t++)
            {
                var p = new FakePlayer { Souls = 6400 };
                var s = new Session { Category = c, Tier = t };
                var m = M();
                Assert.Equal(Block.None, m.Start(p, s));
                Assert.Equal(6400 - Pool.Prices[t - 1], p.Souls);
                Assert.Empty(p.Owned);
                Assert.NotEqual(Outcome.Refunded, m.Land(p, s, s.Pending!.Id));
                m.Finish(p, s);
                var got = Pool.Find(Assert.Single(p.Owned))!;
                Assert.Equal((c, t), (got.Category, got.Tier));
            }
    }

    [Theory]
    [InlineData(799, false)]
    [InlineData(800, true)]
    public void Needs_the_whole_price(int souls, bool ok)
    {
        _p.Souls = souls;
        Assert.Equal(ok ? Block.None : Block.NotEnoughSouls, M().Start(_p, _s));
        Assert.Equal(ok ? 0 : souls, _p.Souls);
    }

    [Fact]
    public void Clicking_again_while_it_spins_does_nothing()
    {
        var m = M();
        m.Start(_p, _s);
        int souls = _p.Souls;
        for (int i = 0; i < 20; i++) Assert.Equal(Block.Busy, m.Start(_p, _s));
        Assert.Equal(souls, _p.Souls);
        Assert.False(m.Select(_s, Category.Spirit, 4));
    }

    [Fact]
    public void A_spin_is_handed_over_once_however_often_it_lands()
    {
        var m = Rigged("upgrade_clip_size");
        m.Start(_p, _s);
        int id = _s.Pending!.Id;
        Assert.Equal(Outcome.Nothing, m.Land(_p, _s, id - 1));
        Assert.Equal(Outcome.Granted, m.Land(_p, _s, id));
        Assert.Equal(Outcome.Nothing, m.Land(_p, _s, id));
        Assert.Equal(Outcome.Nothing, m.Finish(_p, _s));
        Assert.Single(_p.Given);
    }

    [Fact]
    public void Souls_come_back_when_the_game_refuses_the_item()
    {
        foreach (var item in new[] { Pool.Find("upgrade_clip_size")!, AnyImbue })
        {
            var s = new Session { Category = item.Category, Tier = item.Tier };
            _p.GameRefusesItems = true;
            int souls = _p.Souls;
            var m = M();
            m.Start(_p, s);
            Assert.Equal(Outcome.Refunded, m.Finish(_p, s));
            Assert.Equal(souls, _p.Souls);
            Assert.True(s.LastRefunded);
            Assert.Equal(Phase.Idle, s.Phase);
        }
    }

    [Fact]
    public void Losing_the_hero_keeps_the_spin_until_it_can_be_given()
    {
        var m = Rigged("upgrade_clip_size");
        m.Start(_p, _s);
        _p.HasHero = false;
        Assert.Equal(Outcome.Waiting, m.Land(_p, _s, _s.Pending!.Id));
        Assert.Equal(Outcome.Waiting, m.Finish(_p, _s));
        _p.HasHero = true;
        Assert.Equal(Outcome.Granted, m.Land(_p, _s, _s.Pending!.Id));
    }

    [Fact]
    public void Leaving_mid_spin_gives_the_item_at_once()
    {
        var m = M();
        m.Start(_p, _s);
        Assert.Equal(Outcome.Granted, m.Finish(_p, _s));
        Assert.Single(_p.Owned);
    }

    // ---- who may spin ----

    [Fact]
    public void Blocked_spins_cost_nothing()
    {
        int souls = _p.Souls;
        void Expect(Block b) { Assert.Equal(b, M().Start(_p, _s)); Assert.Equal(souls, _p.Souls); Assert.Null(_s.Pending); }

        _p.AtShop = false; Expect(Block.NotAtShop); _p.AtShop = true;
        _p.HasHero = false; Expect(Block.NoHero); _p.HasHero = true;
        _p.ItemSlots = 0; Expect(Block.SlotsFull); _p.ItemSlots = 50;
        foreach (var i in Pool.Draw(Category.Weapon, 1)) _p.Owned.Add(i.Id);
        Expect(Block.SoldOut);
    }

    [Fact]
    public void Shop_rule_can_be_switched_off()
    {
        _p.AtShop = false;
        _rules = _rules with { RequireShop = false };
        Assert.Equal(Block.None, M().Start(_p, _s));
    }

    [Fact]
    public void Nonsense_from_a_client_is_refused()
    {
        foreach (var (c, t) in new[] { ((Category)7, 1), ((Category)(-1), 1), (Category.Spirit, 0), (Category.Spirit, 5), (Category.Spirit, int.MaxValue) })
            Assert.False(M().Select(_s, c, t));
        Assert.Equal((Category.Weapon, 1), (_s.Category, _s.Tier));
        Assert.False(M().Scrap(_p, _s, "upgrade_clip_size"));
        Assert.False(M().Scrap(_p, _s, "ability_golden_idol"));
    }

    // ---- what can come up ----

    [Fact]
    public void Items_that_cannot_be_given_never_come_up()
    {
        _p.Hero = "hero_necro";
        _p.ItemSlots = 200;
        foreach (var i in Pool.Items.Where(i => i.Active).Take(4)) _p.Owned.Add(i.Id);
        var m = M();
        foreach (var c in Enum.GetValues<Category>())
            for (int t = 1; t <= 4; t++)
                Assert.All(m.Eligible(_p, c, t), i => Assert.False(_p.Owned.Contains(i.Id) || i.Active || i.DisabledOn.Contains("hero_necro")));

        Assert.Equal(Excluded.NotForHero, m.Exclusion(_p, Pool.Items.First(i => i.DisabledOn.Contains("hero_necro"))));
        _p.Fits = [];
        Assert.Equal(Excluded.NoAbility, m.Exclusion(_p, AnyImbue));
    }

    [Fact]
    public void A_whole_draw_can_be_bought_out_without_a_repeat()
    {
        _p.ItemSlots = 50;
        _s.Tier = 2;
        var m = M();
        int size = Pool.Draw(_s.Category, 2).Count;
        _rules = _rules with { MaxActives = 50 };
        for (int i = 0; i < size; i++) { Assert.Equal(Block.None, m.Start(_p, _s)); Assert.Equal(Outcome.Granted, m.Finish(_p, _s)); }
        Assert.Equal(size, _p.Owned.Count);
        Assert.Equal(Block.SoldOut, m.Start(_p, _s));
    }

    [Fact]
    public void Every_item_is_equally_likely()
    {
        // Real random numbers. Chi-squared against a limit that a fair machine beats 99.99% of the time.
        var m = M();
        const int spins = 60_000;
        var count = new Dictionary<string, int>();
        _s.Tier = 3;
        for (int i = 0; i < spins; i++)
        {
            m.Start(_p, _s);
            count[_s.Pending!.Item.Id] = count.GetValueOrDefault(_s.Pending.Item.Id) + 1;
            _s.Pending = null; _s.Phase = Phase.Idle; _p.Souls = 100_000;
        }
        int n = Pool.Draw(Category.Weapon, 3).Count;
        Assert.Equal(n, count.Count);
        double expected = spins / (double)n, chi = count.Values.Sum(v => (v - expected) * (v - expected) / expected);
        Assert.True(chi < 50, $"chi-squared {chi:0.0} for {n} items");
    }

    // ---- Corrupted ----

    [Fact]
    public void One_percent_of_expensive_spins_are_corrupted_and_no_cheap_ones()
    {
        var m = M();
        for (int tier = 1; tier <= 4; tier++)
        {
            int hits = 0;
            const int spins = 100_000;
            _s.Tier = tier;
            for (int i = 0; i < spins; i++)
            {
                m.Start(_p, _s);
                if (_s.Pending!.Corrupted) hits++;
                _s.Pending = null; _s.Phase = Phase.Idle; _p.Souls = 100_000;
            }
            if (tier < 3) Assert.Equal(0, hits); else Assert.InRange(hits, 850, 1150); // 1000 +- 4.7 sigma
        }
    }

    [Fact]
    public void Corrupted_reaches_the_player_and_can_be_forced_or_switched_off()
    {
        var item = Pool.Draw(Category.Vitality, 3).First(i => !i.Active);
        var m = Rigged(item.Id, corrupted: true);
        m.Start(_p, _s);
        m.Finish(_p, _s);
        Assert.Equal((item.Id, true, null), Assert.Single(_p.Given));

        _rules = _rules with { ForceCorrupted = true };
        _s.Tier = 4; M().Start(_p, _s); Assert.True(_s.Pending!.Corrupted); M().Finish(_p, _s);
        _s.Tier = 1; M().Start(_p, _s); Assert.False(_s.Pending!.Corrupted); M().Finish(_p, _s);

        _rules = new Rules(CorruptedChance: 0);
        _s.Tier = 4; M(n => 0).Start(_p, _s); Assert.False(_s.Pending!.Corrupted);
    }

    // ---- imbue items ----

    [Fact]
    public void Imbue_items_ask_for_an_ability()
    {
        var m = Rigged(AnyImbue.Id);
        m.Start(_p, _s);
        int id = _s.Pending!.Id;
        Assert.Equal(Outcome.Nothing, m.Choose(_p, _s, id, 0)); // not while it is still spinning
        Assert.Equal(Outcome.ChooseAbility, m.Land(_p, _s, id));
        Assert.Empty(_p.Given);
        Assert.Equal(Outcome.Nothing, m.Choose(_p, _s, id, 2)); // doesn't fit
        Assert.Equal(Outcome.Nothing, m.Choose(_p, _s, id + 1, 1)); // another spin
        Assert.Equal(Outcome.Granted, m.Choose(_p, _s, id, 3));
        Assert.Equal((AnyImbue.Id, false, 3), Assert.Single(_p.Given));
    }

    [Fact]
    public void Imbue_items_use_one_that_fits_when_nobody_chooses()
    {
        var m = Rigged(AnyImbue.Id);
        m.Start(_p, _s);
        _p.RefusedAbilities.Add(0);
        Assert.Equal(Outcome.Granted, m.Finish(_p, _s));
        Assert.Equal(1, _p.Given[0].Ability);
    }

    [Fact]
    public void Imbue_item_with_a_single_fit_skips_the_question()
    {
        _p.Fits = [2];
        var m = Rigged(AnyImbue.Id);
        m.Start(_p, _s);
        Assert.Equal(Outcome.Granted, m.Land(_p, _s, _s.Pending!.Id));
        Assert.Equal(2, _p.Given[0].Ability);
    }

    // ---- scrapping ----

    [Fact]
    public void Scrapping_frees_the_slot_and_pays_nothing()
    {
        var m = M();
        _p.ItemSlots = 1;
        m.Start(_p, _s); m.Finish(_p, _s);
        Assert.Equal(Block.SlotsFull, m.Start(_p, _s));
        int souls = _p.Souls;
        string item = _p.Owned.Single();
        Assert.True(m.Scrap(_p, _s, item));
        Assert.False(m.Scrap(_p, _s, item));
        Assert.Equal(souls, _p.Souls);
        Assert.Equal(Block.None, m.Start(_p, _s));
        Assert.False(m.Scrap(_p, _s, item)); // not while it spins
    }

    // ---- everything at once ----

    [Fact]
    public void No_sequence_of_events_creates_or_loses_souls()
    {
        for (int seed = 0; seed < 400; seed++)
        {
            var r = new Random(seed);
            var p = new FakePlayer { Souls = 60_000 };
            var s = new Session();
            var m = M(r.Next);
            int scrapped = 0;
            for (int step = 0; step < 300; step++)
            {
                switch (r.Next(9))
                {
                    case 0: case 1: m.Start(p, s); break;
                    case 2: m.Select(s, (Category)r.Next(-1, 4), r.Next(-1, 6)); break;
                    case 3: m.Land(p, s, (s.Pending?.Id ?? 0) - r.Next(2)); break;
                    case 4: m.Choose(p, s, s.Pending?.Id ?? 0, r.Next(-1, 5)); break;
                    case 5: if (r.Next(3) == 0) m.Finish(p, s); break;
                    case 6: p.HasHero = r.Next(5) > 0; p.AtShop = r.Next(5) > 0; break;
                    case 7: p.GameRefusesItems = r.Next(6) == 0; p.ItemSlots = 9 + r.Next(4); break;
                    case 8: if (p.Owned.Count > 0) { string i = p.Owned.First(); if (m.Scrap(p, s, i)) scrapped += Pool.Find(i)!.Cost; } break;
                }
                int worth = p.Souls + scrapped + p.Owned.Sum(i => Pool.Find(i)!.Cost) + (s.Pending?.Price ?? 0);
                Assert.True(worth == 60_000, $"seed {seed}, step {step}: {worth}");
                Assert.True(p.Souls >= 0);
                Assert.Equal(s.Phase == Phase.Idle, s.Pending == null);
            }
        }
    }
}
