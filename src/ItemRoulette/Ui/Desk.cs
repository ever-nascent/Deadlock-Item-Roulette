using DeadworksManaged.Api;
using DeadworksManaged.Api.UI;
using static ItemRoulette.Theme;

namespace ItemRoulette;

/// <summary>What a desk needs from the server around it.</summary>
public interface IStage
{
    RouletteConfig Config { get; }
    /// <summary>Runs something later on the game thread.</summary>
    void After(double seconds, Action action);
    void Sound(int slot, string name, float volume = 1);
    void Tell(int slot, string message);
    string? AbilityName(int slot, int ability);
    /// <summary>A spin was settled: logged, and announced when it is special.</summary>
    void Settled(IPlayer player, Spin spin, Outcome outcome);
}

/// <summary>
/// One player at the machine: draws the page, plays the reel, and turns clicks into calls on the rules.
/// Every delayed step carries the visit or spin it belongs to, so a step left over from before does nothing.
/// </summary>
public sealed class Desk(IPlayer player, RecipientFilter to, Machine machine, IStage stage)
{
    // The strip has to be on the player's screen before it is told to move, or it jumps to the end instead.
    private const double StripLead = 0.25, Settle = 0.3, NetworkSlack = 0.15;

    private readonly UIPanel _panel = UI.Panel(PanelId(player.Slot));
    private readonly Random _random = new();

    private int _visit;       // counts openings
    private int _reel, _pool, _result; // which generation of each piece is on screen; 0 = none
    private int _strip;       // which strip inside the reel
    private List<PoolItem> _visible = [];
    private List<string> _cells = []; // item ids in the pool or scrap grid, in order
    private int _lit = -1;
    private string? _armed;   // the item one click away from being scrapped
    private bool _scrapping;
    private double _awaySeconds;
    private string _shown = ""; // what the live parts of the page currently say

    /// <summary>
    /// The game shows a player six messages at a time, each for a fifth of a second, and silently drops the rest; a dropped
    /// message here is a card that never appears. Deadworks sends 21 a second with bursts on top, which goes over as soon as
    /// the player's game stutters. This leaves room for a stutter of a fifth of a second.
    /// </summary>
    public static void Pace() => (UI.BurstSize, UI.RatePerSecond) = (1, 16);

    public static string PanelId(int slot) => $"roulette{slot}";

    public Session Session { get; } = new();
    public bool IsOpen { get; private set; }
    public bool Fast { get; private set; }

    private RouletteConfig Config => stage.Config;
    private double SpinSeconds => Fast ? Config.FastSpinSeconds : Config.SpinSeconds;

    // ---- opening and closing ----

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        _scrapping = false;
        _awaySeconds = 0;
        int visit = ++_visit;
        Draw();
        _panel.RequestCursor(to);
        stage.Sound(player.Slot, "UI.Shop.Enter");
        stage.After(0.12, () => { if (IsOpen && visit == _visit) Slide("1", "translateY(0px)", "0.25s"); });
    }

    /// <summary>Closes the page. A spin that is still running is handed over straight away.</summary>
    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        int visit = ++_visit;
        _panel.ReleaseCursor(to);
        Slide("0", "translateY(36px)", "0.14s");
        stage.Sound(player.Slot, "UI.Shop.Exit");
        stage.After(0.2, () => { if (!IsOpen && visit == _visit) _panel.DestroyLayout(to); });
        HandOverNow();
    }

    /// <summary>The player's screen lost the page (a connection hiccup): draw it again as it stands.</summary>
    public void Redraw()
    {
        if (!IsOpen) return;
        Draw(keepReel: true);
        _panel.RequestCursor(to);
        int visit = _visit;
        stage.After(0.12, () => { if (IsOpen && visit == _visit) Slide("1", "translateY(0px)", "0.1s"); });
    }

    /// <summary>The player is leaving: whatever they paid for is given while the hero still exists.</summary>
    public void Leave()
    {
        IsOpen = false;
        HandOverNow(quiet: true);
        _visit++;
    }

    private void HandOverNow(bool quiet = false)
    {
        if (Session.Pending is not { } spin) return;
        var outcome = machine.Finish(player, Session);
        if (outcome == Outcome.Waiting) { if (!quiet) RetryHandOver(spin.Id); return; }
        if (IsOpen) { Reveal(spin, outcome, null); return; } // they came back while it was waiting
        stage.Settled(player, spin, outcome);
        if (!quiet) stage.Tell(player.Slot, Describe(spin, outcome));
    }

    // No hero right now (mid-swap): keep trying, the item is paid for. Also when the page is opened again meanwhile,
    // because the steps that would have landed this spin belonged to the visit that ended.
    private void RetryHandOver(int spinId) => stage.After(1, () =>
    {
        if (Session.Pending?.Id == spinId) HandOverNow();
    });

    public string Describe(Spin spin, Outcome outcome) => outcome == Outcome.Granted
        ? $"Roulette: you got {(spin.Corrupted ? "a CORRUPTED " : "")}{spin.Item.Name}."
        : $"Roulette: {spin.Item.Name} couldn't be given, so your {Souls(spin.Price)} souls are back.";

    private void Slide(string opacity, string transform, string time)
    {
        _panel.SetStyles(to, "stage", ("transition-property", "opacity, transform"), ("transition-duration", $"{time}, {time}"),
            ("transition-timing-function", "ease-out, ease-out"), ("opacity", opacity), ("transform", transform));
    }

    // ---- clicks ----

    public void Click(string what, string arg = "", string arg2 = "")
    {
        if (!IsOpen || (!_ready && what != "close")) return;
        switch (what)
        {
            case "close": Close(); break;
            case "spin": StartSpin(); break;
            case "dept" when int.TryParse(arg, out int c): Select((Category)c, Session.Tier); break;
            case "price" when int.TryParse(arg, out int t): Select(Session.Category, t); break;
            case "fast": Fast = !Fast; Refresh(0); break;
            case "scrapmode" when Config.AllowScrap && Session.Phase == Phase.Idle: _scrapping = !_scrapping; DrawPool(); Refresh(0); break;
            case "scrap" when Config.AllowScrap && _scrapping: Scrap(arg); break;
            case "ability" when int.TryParse(arg, out int spin) && int.TryParse(arg2, out int ability): Choose(spin, ability); break;
        }
    }

    private void Select(Category category, int tier)
    {
        bool same = category == Session.Category && tier == Session.Tier;
        if ((same && !_scrapping) || !machine.Select(Session, category, tier)) return;
        _scrapping = false;
        Colour();
        if (!same) DrawReel();
        DrawPool();
        Refresh(0);
        stage.Sound(player.Slot, $"UI.Shop.Mod.Hover.{category}", 0.7f);
    }

    private void Scrap(string item)
    {
        int cell = _cells.IndexOf(item);
        if (cell < 0) return;
        if (_armed != item)
        {
            if (_armed != null && _cells.IndexOf(_armed) is >= 0 and var old) Touch(Layout.CellId(_pool, old), ("box-shadow", "0px 0px 0px 0px #00000000"));
            _armed = item;
            Touch(Layout.CellId(_pool, cell), ("box-shadow", $"0px 0px 0px 5px {Red}"));
            return;
        }
        if (machine.Scrap(player, Session, item))
        {
            stage.Sound(player.Slot, "UI.Shop.Item.Destroy");
            stage.Tell(player.Slot, $"Roulette: {machine.Pool.Find(item)!.Name} scrapped.");
        }
        DrawPool();
        Refresh(0);
    }

    // ---- a spin, from click to card ----

    private void StartSpin()
    {
        var block = machine.Start(player, Session);
        if (block != Block.None)
        {
            Refresh(0); // the button already says why
            if (block == Block.SlotsFull && Config.AllowScrap && !_scrapping) { _scrapping = true; DrawPool(); Refresh(0); }
            return;
        }

        var spin = Session.Pending!;
        int visit = _visit;
        if (_scrapping) { _scrapping = false; DrawPool(); }
        Light(-1);
        Refresh(0);
        Pulse("purse", "1.12", 0.18);

        var draw = machine.Eligible(player, Session.Category, Session.Tier);
        var reel = new Reel(_visible, spin.Item, draw, _random);
        string old = Layout.StripId(_reel, _strip);
        _strip = spin.Id;
        string strip = Layout.StripId(_reel, _strip);
        // New strip first: it starts with the same five cards, so taking the old one away can't be seen.
        _panel.AppendChild(to, $"win{_reel}", Layout.Open(Layout.Strip(_reel, _strip, reel.Cards)));
        _panel.RemoveChild(to, old);
        Forget(old, " ");
        Flash(false);
        _visible = [.. reel.Cards.Skip(Reel.Winner - Reel.Visible / 2).Take(Reel.Visible)];
        ShowResult(n => Layout.Waiting(n, "ROLLING", "GOOD LUCK", $"{Souls(spin.Price)} souls on the counter"));
        int ask = _result;
        stage.After(0.15, () => { if (visit == _visit && ask == _result) Touch($"ask_{ask}", ("transform", "rotateZ(5deg)")); });
        stage.Sound(player.Slot, "UI.ItemDraft.RevolverSpin");

        double seconds = SpinSeconds;
        void Step(double at, Action action) => stage.After(at, () => { if (visit == _visit && Session.Pending?.Id == spin.Id) action(); });

        // After a redraw the page already shows the winner's cards, and this strip is gone.
        void Move(double distance, string time, string timing) { if (_strip == spin.Id) _panel.Animate(to, strip, "transform", $"translateX(-{distance}px)", time, timing); }

        Step(StripLead, () => Move(reel.FirstStop, $"{seconds:0.##}s", Reel.Timing));
        foreach (var (at, card) in reel.Ticks(seconds, 0.11))
            Step(StripLead + at, () =>
            {
                Light(_cells.IndexOf(reel.Cards[card].Id));
                stage.Sound(player.Slot, $"UI.Shop.Mod.Hover.{Session.Category}", 0.55f);
            });
        Step(StripLead + seconds + NetworkSlack, () => Move(Reel.Travel, "0.25s", "ease-in-out"));
        Step(StripLead + seconds + NetworkSlack + Settle, () => Land(spin));
    }

    private void Land(Spin spin)
    {
        int visit = _visit;
        var outcome = machine.Land(player, Session, spin.Id);
        if (outcome == Outcome.Waiting) { stage.After(0.5, () => { if (visit == _visit) Land(spin); }); return; }
        if (outcome == Outcome.Nothing) return;

        Flash(true);
        if (outcome != Outcome.ChooseAbility) { Reveal(spin, outcome, null); return; }

        AskAbility(spin);
        stage.Sound(player.Slot, $"UI.ItemDraft.Appear.{spin.Item.Category}");
        Refresh(0);
        stage.After(Config.ChooseSeconds, () => { if (visit == _visit) Choose(spin.Id, spin.Abilities[0]); });
    }

    private void AskAbility(Spin spin)
    {
        var abilities = spin.Abilities.Select(a =>
        {
            var info = stage.AbilityName(player.Slot, a) is { } id ? machine.Pool.Abilities.GetValueOrDefault(id) : null;
            return (a, info?.Name ?? $"Ability {a + 1}", info?.Icon);
        }).ToList();
        ShowResult(n => Layout.ChooseAbility(n, spin, abilities, Config.ChooseSeconds));
    }

    private void Choose(int spinId, int ability)
    {
        if (Session.Pending is not { } spin || spin.Id != spinId) return;
        var outcome = machine.Choose(player, Session, spinId, ability);
        if (outcome == Outcome.Waiting) { int visit = _visit; stage.After(0.5, () => { if (visit == _visit) Choose(spinId, ability); }); return; }
        if (outcome == Outcome.Nothing) return;
        string? id = stage.AbilityName(player.Slot, ability);
        Reveal(spin, outcome, id != null && machine.Pool.Abilities.TryGetValue(id, out var info) ? info.Name : $"ability {ability + 1}");
    }

    private void Reveal(Spin spin, Outcome outcome, string? ability)
    {
        stage.Settled(player, spin, outcome);
        if (outcome == Outcome.Refunded)
        {
            ShowResult(n => Layout.Refunded(n, spin));
            DrawPool();
            Refresh(0);
            return;
        }

        DrawPool(); // the item is owned now, so the odds have changed
        ShowResult(n => Layout.Won(n, spin, ability));
        Refresh(0);
        stage.Sound(player.Slot, spin.Corrupted ? "UI.ItemDraft.Appear.Legendary" : $"UI.ItemDraft.Appear.{spin.Item.Category}");

        int n = _result, visit = _visit;
        void Step(double at, Action action) => stage.After(at, () => { if (visit == _visit && n == _result) action(); });
        Step(0.12, () =>
        {
            Pop($"star_{n}", "1.12", "rotateZ(4deg)", null, 0.24);
            Pop($"got_{n}", "1.1", "rotateZ(-4deg)", "1", 0.18);
        });
        Step(0.4, () =>
        {
            Pop($"star_{n}", "1.0", "rotateZ(0deg)", null, 0.16);
            Pop($"got_{n}", "1.0", "rotateZ(-4deg)", "1", 0.14);
        });
        if (spin.Corrupted) Step(0.6, () => Pop($"stamp_{n}", "1.0", "rotateZ(-3deg)", "1", 0.16));
    }

    private void Pop(string node, string scale, string transform, string? opacity, double seconds)
    {
        string time = $"{seconds:0.##}s";
        List<(string, string)> styles = [("transition-property", "pre-transform-scale2d, transform, opacity"), ("transition-duration", $"{time}, {time}, {time}"),
            ("transition-timing-function", "ease-out, ease-out, ease-out"), ("pre-transform-scale2d", scale), ("transform", transform)];
        if (opacity != null) styles.Add(("opacity", opacity));
        Touch(node, [.. styles]);
    }

    private void Pulse(string node, string scale, double seconds)
    {
        int visit = _visit;
        _panel.SetStyle(to, node, "pre-transform-scale2d", scale);
        stage.After(seconds, () => { if (visit == _visit && IsOpen) _panel.SetStyle(to, node, "pre-transform-scale2d", "1.0"); });
    }

    /// <summary>The winner's window lights up when the reel stops.</summary>
    private void Flash(bool on) => _panel.SetStyles(to, "frame", ("border-color", on ? Mint : Black), ("pre-transform-scale2d", on ? "1.04" : "1.0"));

    /// <summary>Rings the pool card that is under the pointer; -1 for none.</summary>
    private void Light(int cell)
    {
        if (cell == _lit) return;
        if (cell < 0) _panel.SetStyle(to, "ring", "visibility", "collapse");
        else
        {
            var (x, y, w, h) = Layout.CellSpot(cell, _cells.Count);
            _panel.SetStyles(to, "ring", ("visibility", "visible"), ("width", Px(w + 8)), ("height", Px(h + 8)), ("transform", $"translateX({Px(x - 4)}) translateY({Px(y - 4)})"));
        }
        _lit = cell;
    }

    // ---- drawing ----

    /// <summary>
    /// Sends the page in four pieces over a few server ticks, all before it fades in. Packing a message takes the server
    /// four times as long when it is twice as big; in one piece it was a 20 ms hitch for everyone on the server.
    /// </summary>
    private void Draw(bool keepReel = false)
    {
        _ready = false;
        _shown = "";
        _touched.Clear();
        if (!keepReel || _visible.Count < Reel.Visible) Shuffle();
        _strip = _reel = _pool = 0;
        _lit = -1;
        _panel.BuildLayout(to, Layout.Open(Layout.Page(Session.Category)));

        int visit = _visit, drawing = ++_drawing;
        void Then(double at, Action action) => stage.After(at, () => { if (visit == _visit && drawing == _drawing) action(); });
        Then(0.02, () =>
        {
            // Redrawn in the middle of a spin: say so, and let the spin's own steps show the result.
            var result = Session.Phase != Phase.Idle ? Layout.Waiting(_result = ++_generation, "ROLLING", "GOOD LUCK", "your result is on its way")
                : Layout.Waiting(_result = ++_generation, "NO SALE YET", "WHAT WILL IT BE?", "pick a draw, then spin");
            _panel.AppendChild(to, "side", Layout.Open(Layout.Side(Session.Category, Config, result)));
        });
        Then(0.04, () => DrawReel(shuffle: false));
        Then(0.06, () =>
        {
            DrawPool();
            _ready = true;
            Colour();
            Refresh(0);
            if (Session.Phase == Phase.ChoosingAbility && Session.Pending is { } spin) AskAbility(spin);
        });
    }
    private bool _ready; // the whole page has been sent; until then there is nothing to click or update
    private int _drawing;

    /// <summary>Builds a page for nobody, so the first player to open one doesn't wait for .NET to compile it.</summary>
    public static void WarmUp(Pool pool, RouletteConfig config)
    {
        var panel = UI.Panel("roulettewarm");
        var nobody = new RecipientFilter();
        var items = pool.Draw(Category.Spirit, 4).ToList();
        for (int i = 0; i < 15; i++)
        {
            panel.BuildLayout(nobody, Layout.Open(Layout.Page(Category.Spirit)));
            panel.AppendChild(nobody, "side", Layout.Open(Layout.Side(Category.Spirit, config, Layout.Waiting(1, "", "", ""))));
            panel.AppendChild(nobody, "reels", Layout.Open(Layout.ReelBox(1, Category.Spirit, 4, items.Take(5).ToList())));
            panel.AppendChild(nobody, "pools", Layout.Open(Layout.PoolBox(1, Category.Spirit, 4, items.ConvertAll(x => (x, Excluded.No)), null)));
        }
    }

    /// <summary>Swaps one piece for a new version without a flash: the new one goes on top, then the old one goes.</summary>
    private void Replace(string holder, string prefix, ref int generation, Func<int, UINode> build)
    {
        int old = generation;
        generation = ++_generation;
        _panel.AppendChild(to, holder, Layout.Open(build(generation)));
        if (old == 0) return;
        _panel.RemoveChild(to, prefix + old);
        Forget(prefix + old, '_' + old.ToString());
    }

    /// <summary>
    /// A moment later, when the connection is quiet: removes the old piece again in case the first message was lost, and the
    /// styled nodes inside it by name, because Deadworks keeps re-sending styles until their own node is removed.
    /// </summary>
    private void Forget(string piece, string suffix)
    {
        var inside = _touched.Where(t => t.EndsWith(suffix)).ToList();
        _touched.ExceptWith(inside);
        int visit = _visit;
        stage.After(1.2, () =>
        {
            if (visit != _visit) return;
            _panel.RemoveChild(to, piece);
            foreach (string node in inside) _panel.RemoveChild(to, node);
        });
    }
    private int _generation;
    private readonly HashSet<string> _touched = [];

    /// <summary>Changes the style of a node that belongs to one generation of a piece (its id ends in _generation).</summary>
    private void Touch(string node, params (string, string)[] styles)
    {
        _touched.Add(node);
        _panel.SetStyles(to, node, styles);
    }

    private void Shuffle()
    {
        var items = machine.Eligible(player, Session.Category, Session.Tier);
        _visible = Reel.Shuffle(items.Count > 0 ? items : machine.Pool.Draw(Session.Category, Session.Tier), _random);
    }

    private void DrawReel(bool shuffle = true)
    {
        if (shuffle) Shuffle();
        _strip = 0;
        Flash(false);
        Replace("reels", "reel", ref _reel, n => Layout.ReelBox(n, Session.Category, Session.Tier, _visible));
    }

    private void DrawPool()
    {
        Light(-1);
        Replace("pools", "pool", ref _pool, Pool);
    }

    private UINode Pool(int n)
    {
        _armed = null;
        _owned = OwnedKey();
        if (_scrapping)
        {
            var owned = player.Items.Select(machine.Pool.Find).OfType<PoolItem>().OrderBy(i => i.Tier).ThenBy(i => i.Name).ToList();
            _cells = owned.ConvertAll(i => i.Id);
            return Layout.ScrapBox(n, Session.Category, owned);
        }
        var items = machine.Pool.Draw(Session.Category, Session.Tier).Select(i => (i, machine.Exclusion(player, i))).ToList();
        _cells = items.ConvertAll(i => i.i.Id);
        return Layout.PoolBox(n, Session.Category, Session.Tier, items, Session is { Last: { } last, LastRefunded: false } && player.Items.Contains(last.Item.Id) ? last.Item.Id : null);
    }
    private string _owned = "";
    private string OwnedKey() => string.Join(',', player.Items.Order()) + player.Hero;

    private void ShowResult(Func<int, UINode> build) => Replace("results", "res", ref _result, build);

    private void Colour()
    {
        var p = Of(Session.Category);
        foreach (var c in Enum.GetValues<Category>()) _panel.SetStyle(to, "tab" + (int)c, "height", Px(Layout.TabHeight(c == Session.Category)));
        _panel.SetStyle(to, "tint", "background-color", p.Tint);
        _panel.SetStyle(to, "spine", "background-color", p.Tab);
        _panel.SetStyle(to, "mastline", "border", $"2px solid {p.Accent}");
        _panel.SetStyle(to, "title", "text-shadow", $"2px 2px 0px {p.Accent}");
        _panel.SetStyle(to, "motto", "color", p.Accent);
        _panel.SetStyle(to, "price4line", "border", $"1px solid {p.Accent}");
        _panel.SetStyle(to, "spinline", "border", $"2px solid {p.Accent}");
    }

    /// <summary>
    /// Brings souls, slots, prices and the button up to date, sending only when something changed. Called on every click
    /// and a few times a second while the page is open.
    /// </summary>
    public void Refresh(double elapsed)
    {
        if (!IsOpen || !_ready) return;
        if (elapsed > 0 && Session.Phase == Phase.Idle)
        {
            // Pushed out of the shop: a second's grace, then give the player their controls back.
            _awaySeconds = Config.RequireShop && !player.AtShop ? _awaySeconds + elapsed : 0;
            if (_awaySeconds > 1) { Close(); return; }
            if (_owned != OwnedKey()) DrawPool();
        }

        var block = machine.Check(player, Session);
        int souls = player.Souls, price = Session.Price;
        string slots = $"{player.Items.Count} / {player.ItemSlots}";
        string now = $"{souls}|{slots}|{block}|{Session.Phase}|{Session.Category}|{Session.Tier}|{Fast}|{_scrapping}";
        if (now == _shown) return;
        _shown = now;

        _panel.Set(to, "souls", Souls(souls));
        _panel.Set(to, "slots", slots);
        _panel.Set(to, "costT", Souls(price));
        _panel.Set(to, "fastT", Fast ? "FAST REEL: ON" : "FAST REEL: OFF");
        _panel.Set(to, "scrapModeT", _scrapping ? "BACK TO THE DRAW" : "SCRAP AN ITEM");

        for (int tier = 1; tier <= 4; tier++)
        {
            bool on = tier == Session.Tier, afford = souls >= ItemRoulette.Pool.Prices[tier - 1];
            _panel.SetStyle(to, "price" + tier, "pre-transform-scale2d", on ? "1.16" : "0.92");
            _panel.SetStyle(to, $"price{tier}T", "color", afford ? on ? Mint : DimMint : on ? Short : "#8f5a50");
        }

        var (text, note, size) = block switch
        {
            Block.None => ("SPIN", "", 44),
            Block.Busy when Session.Phase == Phase.ChoosingAbility => ("PICK AN ABILITY", "", 28),
            Block.Busy => ("SPINNING...", "", 32),
            Block.NotEnoughSouls => ("NOT ENOUGH SOULS", $"{Souls(price - souls)} MORE FOR THIS DRAW", 27),
            Block.SlotsFull => ("ITEM SLOTS FULL", Config.AllowScrap ? "SCRAP AN ITEM TO MAKE ROOM" : "", 28),
            Block.SoldOut => ("SOLD OUT", "NOTHING LEFT TO WIN IN THIS DRAW", 32),
            Block.NotAtShop => ("NOT AT A SHOP", "", 30),
            _ => ("WAITING FOR YOUR HERO", "", 22),
        };
        bool ready = block == Block.None, busy = block == Block.Busy;
        _panel.Set(to, "spinT", text);
        _panel.Set(to, "spinS", note);
        _panel.SetStyles(to, "spinT", ("font-size", Px(size)), ("color", ready || busy ? Cream : Short));
        _panel.SetStyle(to, "spinS", "visibility", note == "" ? "collapse" : "visible");
        _panel.SetStyle(to, "cost", "visibility", ready ? "visible" : "collapse");
        _panel.SetStyle(to, "spin", "background-color", ready ? Black : "#3b332a");
        _panel.SetStyle(to, "spinline", "border", $"2px solid {(ready ? Of(Session.Category).Accent : busy ? Tan : "#e2705c")}");
    }
}
