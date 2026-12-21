using DeadworksManaged.Api;
using Xunit;

namespace ItemRoulette.Tests;

/// <summary>The page's own logic: clicks, timers left over from before, closing in the middle of things.</summary>
public sealed class DeskTests
{
    private static readonly Pool Pool = Pool.Load();

    private sealed class Stage : IStage
    {
        private readonly PriorityQueue<Action, (double, int)> _later = new();
        private int _order;
        public double Now;
        public RouletteConfig Config { get; } = new();
        public List<string> Told = [];
        public List<(Spin Spin, Outcome Outcome)> Done = [];
        public void After(double seconds, Action action) => _later.Enqueue(action, (Now + seconds, _order++));
        public void Sound(int slot, string name, float volume) { }
        public void Tell(int slot, string message) => Told.Add(message);
        public string? AbilityName(int slot, int ability) => null;
        public void Settled(IPlayer player, Spin spin, Outcome outcome) => Done.Add((spin, outcome));
        public void Run(double seconds)
        {
            double end = Now + seconds;
            while (_later.TryPeek(out var a, out var at) && at.Item1 <= end) { _later.Dequeue(); Now = at.Item1; a(); }
            Now = end;
        }
    }

    private static (Desk Desk, FakePlayer Player, Stage Stage, Machine Machine) New(string? land = null, int slot = 5)
    {
        var stage = new Stage();
        var player = new FakePlayer { Slot = slot, Souls = 10_000 };
        Machine machine = null!;
        // With land set, every spin gives that item: the first number picks the item, the second is the Corrupted roll.
        machine = new Machine(Pool, () => stage.Config.Rules, land == null ? null : n =>
        {
            var item = Pool.Items.First(i => i.Name == land);
            int at = machine.Eligible(player, item.Category, item.Tier).IndexOf(item);
            return at >= 0 && n == machine.Eligible(player, item.Category, item.Tier).Count ? at : n - 1;
        });
        var desk = new Desk(player, RecipientFilter.Single(slot), machine, stage);
        if (land != null) { var i = Pool.Items.First(x => x.Name == land); machine.Select(desk.Session, i.Category, i.Tier); }
        desk.Open();
        stage.Run(1);
        return (desk, player, stage, machine);
    }

    [Fact]
    public void A_spin_takes_its_time_then_gives_one_item()
    {
        var (desk, player, stage, _) = New();
        desk.Click("spin");
        Assert.Equal(9200, player.Souls);
        stage.Run(3);
        Assert.Empty(player.Given);
        stage.Run(3);
        Assert.Single(player.Given);
        Assert.Single(stage.Done);
        Assert.Equal(Phase.Idle, desk.Session.Phase);
    }

    [Fact]
    public void Hammering_the_button_pays_once()
    {
        var (desk, player, stage, _) = New();
        for (int i = 0; i < 50; i++) { desk.Click("spin"); stage.Run(0.02); }
        stage.Run(10);
        Assert.Single(player.Given);
        Assert.Equal(9200, player.Souls);
    }

    [Theory]
    [InlineData(0.0)] [InlineData(0.3)] [InlineData(2.0)] [InlineData(4.4)] [InlineData(4.69)]
    public void Closing_during_a_spin_hands_the_item_over_once(double after)
    {
        var (desk, player, stage, _) = New();
        desk.Click("spin");
        stage.Run(after);
        desk.Click("close");
        Assert.Single(player.Given);
        stage.Run(30);
        Assert.Single(player.Given);
        Assert.Single(stage.Done);
        Assert.Equal(9200, player.Souls);
        Assert.False(desk.IsOpen);
        Assert.Contains("you got", Assert.Single(stage.Told));
    }

    [Fact]
    public void Steps_of_an_old_visit_do_not_touch_a_new_spin()
    {
        var (desk, player, stage, _) = New();
        desk.Click("spin");
        stage.Run(2);
        desk.Close();
        desk.Open();
        stage.Run(0.1);
        desk.Click("spin");
        stage.Run(2.9); // the first spin's landing falls in here
        Assert.Single(player.Given);
        Assert.Equal(Phase.Spinning, desk.Session.Phase);
        stage.Run(3);
        Assert.Equal(2, player.Given.Count);
        Assert.Equal(8400, player.Souls);
    }

    [Fact]
    public void Leaving_the_server_during_a_spin_gives_the_item_first()
    {
        var (desk, player, stage, _) = New();
        desk.Click("spin");
        desk.Leave();
        stage.Run(30);
        Assert.Single(player.Given);
    }

    [Fact]
    public void Closing_without_a_hero_waits_for_one()
    {
        var (desk, player, stage, _) = New();
        desk.Click("spin");
        player.HasHero = false;
        desk.Close();
        stage.Run(5);
        Assert.Empty(player.Given);
        player.HasHero = true;
        stage.Run(2);
        Assert.Single(player.Given);
        Assert.Single(stage.Done);
    }

    [Fact]
    public void Coming_back_while_a_paid_item_waits_still_gives_it()
    {
        var (desk, player, stage, _) = New();
        desk.Click("spin");
        player.HasHero = false;
        desk.Close();
        desk.Open();
        stage.Run(3);
        player.HasHero = true;
        stage.Run(2);
        Assert.Single(player.Given);
        Assert.Single(stage.Done);
        Assert.Equal(Phase.Idle, desk.Session.Phase);
    }

    [Fact]
    public void Landing_without_a_hero_waits_for_one()
    {
        var (desk, player, stage, _) = New();
        desk.Click("spin");
        player.HasHero = false;
        stage.Run(8);
        Assert.Empty(player.Given);
        player.HasHero = true;
        stage.Run(1);
        Assert.Single(player.Given);
    }

    [Fact]
    public void Draws_cannot_be_changed_during_a_spin()
    {
        var (desk, player, stage, _) = New();
        desk.Click("spin");
        desk.Click("dept", "2"); desk.Click("price", "4"); desk.Click("scrapmode"); desk.Click("scrap", "x");
        Assert.Equal((Category.Weapon, 1), (desk.Session.Category, desk.Session.Tier));
        stage.Run(6);
        Assert.Equal(Category.Weapon, Pool.Find(player.Given.Single().Item)!.Category);
    }

    [Fact]
    public void Imbue_items_ask_then_use_the_choice()
    {
        var (desk, player, stage, _) = New("Echo Shard");
        desk.Click("spin");
        stage.Run(6);
        Assert.Equal(Phase.ChoosingAbility, desk.Session.Phase);
        string id = desk.Session.Pending!.Id.ToString();
        desk.Click("ability", id, "2");   // not one that fits
        desk.Click("ability", "999", "1"); // not this spin
        Assert.Empty(player.Given);
        desk.Click("ability", id, "1");
        desk.Click("ability", id, "3");   // too late
        stage.Run(30);
        Assert.Equal(1, Assert.Single(player.Given).Ability);
    }

    [Fact]
    public void Imbue_choice_times_out_on_the_first_ability()
    {
        var (desk, player, stage, _) = New("Echo Shard");
        desk.Click("spin");
        stage.Run(6 + stage.Config.ChooseSeconds);
        Assert.Equal(0, Assert.Single(player.Given).Ability);
    }

    [Fact]
    public void Walking_away_closes_the_page_but_not_during_a_spin()
    {
        var (desk, player, stage, _) = New();
        desk.Click("spin");
        player.AtShop = false;
        for (int i = 0; i < 16; i++) { stage.Run(.25); desk.Refresh(.25); }
        Assert.True(desk.IsOpen);
        for (int i = 0; i < 16; i++) { stage.Run(.25); desk.Refresh(.25); }
        Assert.False(desk.IsOpen);
        Assert.Single(player.Given);
    }

    [Fact]
    public void Scrapping_takes_two_clicks_on_the_same_item()
    {
        var (desk, player, stage, _) = New();
        var ids = Pool.Items.Take(3).Select(i => i.Id).ToList();
        foreach (string id in ids) player.Owned.Add(id);
        desk.Click("scrap", ids[0]); desk.Click("scrap", ids[0]); // not in scrap mode
        Assert.Equal(3, player.Owned.Count);
        desk.Click("scrapmode");
        desk.Click("scrap", ids[0]); desk.Click("scrap", ids[1]); // two different ones
        Assert.Equal(3, player.Owned.Count);
        desk.Click("scrap", ids[1]);
        Assert.Equal([ids[0], ids[2]], player.Owned.Order().Intersect(ids).OrderBy(ids.IndexOf));
        Assert.Equal(10_000, player.Souls);
    }

    [Fact]
    public void Redrawing_during_a_spin_loses_nothing()
    {
        var (desk, player, stage, _) = New();
        desk.Click("spin");
        stage.Run(1);
        desk.Redraw();
        stage.Run(10);
        Assert.Single(player.Given);
    }

    [Fact]
    public void Random_clicking_never_loses_or_makes_souls()
    {
        var random = new Random(7);
        string[] clicks = ["spin", "spin", "spin", "close", "dept", "price", "fast", "scrapmode", "scrap", "ability", "nonsense"];
        for (int run = 0; run < 12; run++)
        {
            var (desk, player, stage, _) = New(slot: 10 + run);
            player.Souls = 60_000;
            for (int step = 0; step < 400; step++)
            {
                if (random.Next(40) == 0) player.HasHero = !player.HasHero;
                if (random.Next(60) == 0) player.GameRefusesItems = !player.GameRefusesItems;
                if (random.Next(40) == 0) desk.Redraw();
                if (!desk.IsOpen && random.Next(3) == 0) desk.Open();
                string click = clicks[random.Next(clicks.Length)];
                string arg = click == "scrap" && player.Owned.Count > 0 ? player.Owned.First() : click == "ability" ? (desk.Session.Pending?.Id ?? 0).ToString() : random.Next(-1, 6).ToString();
                desk.Click(click, arg, random.Next(-1, 5).ToString());
                stage.Run(random.NextDouble() * 1.5);
                desk.Refresh(.25);
            }
            player.HasHero = true;
            stage.Run(60);
            Assert.Null(desk.Session.Pending);
            int spent = stage.Done.Where(d => d.Outcome == Outcome.Granted).Sum(d => d.Spin.Price);
            Assert.Equal(60_000 - spent, player.Souls);
            Assert.Equal(player.Given.Count, stage.Done.Count(d => d.Outcome == Outcome.Granted));
        }
    }
}
