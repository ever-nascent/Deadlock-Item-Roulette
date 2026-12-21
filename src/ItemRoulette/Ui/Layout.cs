using DeadworksManaged.Api.UI;
using static ItemRoulette.Theme;

namespace ItemRoulette;

/// <summary>
/// Builds the pieces of the shop page. Sizes are in Panorama's 1080p units; the page is 1280x760.
/// The client looks nodes up by id once and remembers them, so a piece that is replaced gets new ids (the number n).
/// </summary>
internal static class Layout
{
    public const int GridX = 18, GridY = 46, GridW = 756, GridH = 252;

    // ---- the page itself, sent once when the shop opens ----

    /// <summary>The left side and the empty places the rest goes into: "reels", "pools" and "side".</summary>
    public static UINode Page(Category cat)
    {
        var p = Of(cat);
        var tabs = UI.Vertical().At(8, 24).Size(84, 420);
        foreach (var c in Enum.GetValues<Category>()) tabs.Add(Tab(c, c == cat));

        var page = Box(80, 6, 1192, 748).Add(
            Box(0, 0, 1192, 748).Art(Theme.Page, "100% 165%"),
            Box(0, 0, 1192, 748, "tint").Fill(p.Tint),
            Box(0, 0, 12, 748, "spine").Fill(p.Tab),
            Box(28, 14, 404, 72).Fill(Black).Add(
                Box(5, 5, 394, 62, "mastline").Border(2, p.Accent),
                Text("ROULETTE SHOP", 41, Cream, "title", 2).WithStyles(("horizontal-align", "center"), ("margin-top", "5px"), ("text-shadow", $"2px 2px 0px {p.Accent}")),
                Text("ITEMS OF CHANCE · BOUGHT, NEVER SOLD", 12, p.Accent, "motto", 3).WithStyles(("horizontal-align", "center"), ("margin-top", "50px"))),
            Step(1, "PICK A DEPARTMENT"), Step(2, "PICK A PRICE"), Step(3, "SPIN — KEEP WHAT LANDS"),
            Box(28, 98, 792, 288, "reels"),
            // the window the winner stops in; outside the reel so it can flash without being rebuilt
            Box(344, 122, 160, 240, "frame").Border(4, Black).Round("11px").WithTransition("border-color", "0.18s", "ease-out").WithTransition("pre-transform-scale2d", "0.18s", "ease-out"),
            Box(28, 426, 792, 312, "pools"),
            Box(0, 0, 10, 10, "ring").Border(4, Mint).Round("7px").WithStyle("visibility", "collapse"),
            Prices(),
            Box(844, 14, 324, 724, "side"));

        var stage = UI.Container("stage").Size(1280, 760).Center().WithStyles(("ui-scale", "112%"), ("opacity", "0"), ("transform", "translateY(36px)")).Add(tabs, page,
            UI.Button("close", "×", "close").At(1234, -8).Size(46, 46).Fill(Black).Border(2, Cream).Round("23px")
                .WithTextStyles(("color", Cream), ("font-size", "32px"), ("font-weight", "bold"), ("horizontal-align", "center"), ("vertical-align", "center"), ("font-family", Heading))
                .WithHoverStyle("background-color", Red));
        return UI.Container("dim").WithStyles(("width", "100%"), ("height", "100%"), ("background-color", "#000000a8")).Add(stage);
    }

    public static UINode Side(Category cat, RouletteConfig cfg, UINode result) => Box(0, 0, 324, 724).Add(
        Slip(cfg, result),
        SpinButton(Of(cat)),
        SmallButton(0, "fast", "fast"),
        SmallButton(166, "scrapMode", "scrapmode").WithStyle("visibility", cfg.AllowScrap ? "visible" : "collapse"));

    private static UIButton Tab(Category c, bool on) =>
        UI.Button("tab" + (int)c, "").OnClick("dept", ((int)c).ToString()).Size(84, TabHeight(on)).WithStyles(("margin-bottom", "8px"), ("overflow", "clip"))
            .WithTransition("height", "0.18s", "ease-out").WithHoverStyle("brightness", "1.25").Add(
                Box(0, 0, 84, 271).Art(TabShape).WithStyle("wash-color", Of(c).Tab),
                Box(12, 0, 56, 56).Art(TabIcon(c), "contain").WithStyle("vertical-align", "center"),
                Box(0, 0, 84, 271).Art(TabEdge).WithStyle("opacity", "0.6"));

    public static int TabHeight(bool on) => on ? 175 : 73;

    private static UIContainer Step(int n, string text) =>
        UI.Horizontal().At(456, 14 + (n - 1) * 24).WithStyle("height", "24px").Add(
            Box(0, 2, 20, 20).Fill(Black).Round("10px").Add(Text(n.ToString(), 13, Cream).Center()),
            Text(text, 15, Ink, null, 1).WithStyles(("margin-left", "9px"), ("vertical-align", "center")));

    // ---- the four price labels, plain to ornate ----

    private static UIContainer Prices()
    {
        var row = UI.Horizontal().At(38, 398).Size(440, 64);
        for (int tier = 1; tier <= 4; tier++)
        {
            var b = UI.Button("price" + tier, "").OnClick("price", tier.ToString()).Size(tier == 4 ? 104 : 98, 42)
                .WithStyles(("margin-right", "11px"), ("vertical-align", "center"), ("background-color", Black), ("border-radius", tier == 1 ? "1px" : "5px"),
                    ("transform", "rotateZ(-5deg)"), ("pre-transform-scale2d", "0.92"))
                .WithTransition("pre-transform-scale2d", "0.15s", "ease-out").WithHoverStyle("background-color", "#33291c");
            if (tier == 2) b.Add(Box(3, 3, 92, 36).Border(1, "#7d776c").Round("4px"));
            if (tier == 3) b.Add(Box(4, 4, 90, 34).WithStyle("border", "2px dashed #cfc7b6").Round("6px"));
            if (tier == 4) b.Add(Box(3, 3, 98, 36, "price4line").Border(1, "#cc8932").Round("4px"), Text("★", 9, "#cfc3ad").At(8, 3), Text("★", 9, "#cfc3ad").At(88, 3));
            row.Add(b.Add(Text(Souls(Pool.Prices[tier - 1]), 22 + tier, DimMint, "price" + tier + "T").Center()));
        }
        return row;
    }

    // ---- right-hand side: the sales slip, the button, two switches ----

    private static UIContainer Slip(RouletteConfig cfg, UINode result)
    {
        string odds = cfg.ForceCorrupted ? "Testing: every 3,200 and 6,400 item is Corrupted" : $"{cfg.CorruptedChance * 100:0.##}% of 3,200 and 6,400 spins come back Corrupted";
        return Box(0, 0, 324, 568).WithStyles(("transform", "rotateZ(1.1deg)"), ("background-color", Paper), ("box-shadow", "0px 5px 12px #00000090"),
                ("border-top", $"3px dashed #cbbd9c"), ("border-bottom", $"3px dashed #cbbd9c")).Add(
            Box(0, 0, 324, 562).Art(PaperTexture, "cover").WithStyle("opacity", "0.35"),
            Text("SALES SLIP", 12, Ink, null, 2).At(18, 14), Text("ALL SALES FINAL", 12, Ink, null, 2).WithStyles(("horizontal-align", "right"), ("margin-top", "14px"), ("margin-right", "18px")),
            Box(18, 34, 288, 1).Fill(Ink), Box(18, 37, 288, 1).Fill(Ink),
            Text("YOUR SOULS", 14, Ink, null, 2).At(20, 58),
            UI.Horizontal("purse").WithStyles(("height", "40px"), ("margin-top", "46px"), ("margin-right", "18px"), ("horizontal-align", "right"), ("padding", "0px 14px 0px 12px"),
                    ("background-color", Black), ("transform", "rotateZ(-5deg)")).WithTransition("pre-transform-scale2d", "0.18s", "ease-out").Add(
                SoulIcon(26, Mint), Text("0", 27, Mint, "souls").WithStyle("vertical-align", "center")),
            Text("ITEM SLOTS", 12, Ink, null, 2).At(20, 100), Text("", 15, Ink, "slots").WithStyles(("horizontal-align", "right"), ("margin-top", "97px"), ("margin-right", "20px")),
            Rule(122),
            Box(0, 126, 324, 380, "results").Add(result),
            Rule(510),
            Text("Nothing bought here can be sold", 12.5, Ink, null, 0, Body).WithStyles(("horizontal-align", "center"), ("margin-top", "518px")),
            Text(odds, 12.5, Ink, null, 0, Body).WithStyles(("horizontal-align", "center"), ("margin-top", "536px")));
    }

    private static UIContainer Rule(int y) => Box(18, y, 288, 2).WithStyle("border-top", "2px dashed #1a15108c");

    public static UIContainer SoulIcon(int h, string color, string? id = null) =>
        UI.Container(id).Size(h * .55, h).Art(Soul, "contain").WithStyles(("wash-color", color), ("vertical-align", "center"), ("margin-right", Px(h * .22)));

    private static UIButton SpinButton(Palette p) =>
        UI.Button("spin", "").OnClick("spin").At(0, 584).Size(324, 92).Fill(Black).WithStyle("box-shadow", "0px 6px 0px #00000088")
            .WithTransition("transform", "0.08s", "ease-out").WithPressStyle("transform", "translateY(4px)").WithHoverStyle("background-color", "#2a2118").Add(
                Box(5, 5, 314, 82, "spinline").Border(2, p.Accent),
                UI.Vertical().Center().Add(
                    UI.Horizontal().WithStyle("horizontal-align", "center").Add(
                        Text("SPIN", 44, Cream, "spinT", 2).WithStyle("vertical-align", "center"),
                        UI.Horizontal("cost").WithStyles(("margin-left", "18px"), ("vertical-align", "center"), ("transform", "rotateZ(-5deg)")).Add(
                            SoulIcon(32, Mint), Text("800", 35, Mint, "costT").WithStyle("vertical-align", "center"))),
                    Text("", 13, Short, "spinS", 1).WithStyles(("horizontal-align", "center"), ("visibility", "collapse"))));

    private static UIButton SmallButton(int x, string id, string click) =>
        UI.Button(id, "").OnClick(click).At(x, 692).Size(158, 32).Fill("#110d09d0").WithHoverStyle("background-color", "#3b332a").Add(
            Text("", 13, Cream, id + "T", 1).Center());

    // ---- a card, as the game's shop draws them: backer by department and price, icon, name plate ----

    private static double NameSize(string name, double w)
    {
        // The longest word decides, because it can't wrap; long names get smaller type as well.
        int longest = name.Split(' ', '-').Max(s => s.Length);
        double size = w * 13 / 73 * (name.Length <= 14 ? 1 : name.Length <= 19 ? .92 : name.Length <= 22 ? .85 : .77);
        return Math.Round(Math.Min(size, w * 1.62 / longest), 1);
    }

    public static T Face<T>(T card, PoolItem i, double w, bool dim = false) where T : UINode
    {
        double h = Math.Round(w * 128 / 82);
        string top = Px(w / 2);
        string text = i.Tier == 4 ? Of(i.Category).PlateText : Ink;
        card.Size(w, h).Art(CardBacker(i), "cover").Round(i.Active ? $"{top} {top} 5px 5px" : "5px");
        double pad = i.Active ? Math.Round(w * .03) : 0;
        card.Add(UI.Image("", i.Icon).At(pad, pad).Size(w - 2 * pad, w - 2 * pad).Round(i.Active ? top : "5px 5px 0px 0px"));
        if (i.Imbue)
            card.Add(Text("IMBUE", Math.Max(8, w * .11), "#d4b8f0", null, 1).WithStyles(("width", "100%"), ("margin-top", Px(Math.Round(w * .84))), ("height", Px(Math.Round(w * .16))),
                ("text-align", "center"), ("background-color", "#5a3a8a")));
        card.Add(UI.Container().Size(w, h - w).WithStyle("vertical-align", "bottom").Add(
            Text(i.Name, NameSize(i.Name, w), text).Center().WithStyles(("text-align", "center"), ("line-height", "92%"), ("max-width", "96%"))));
        if (dim) card.WithStyles(("opacity", "0.38"), ("saturation", "0.1"));
        return card;
    }

    // ---- the reel ----

    public static UIContainer ReelBox(int n, Category cat, int tier, IReadOnlyList<PoolItem> cards)
    {
        var p = Of(cat);
        UIContainer Ring(int d) => UI.Container().Size(d, d).Center().Border(2, p.Line + "80").Round(Px(d / 2.0));
        return Box(0, 0, 792, 288, $"reel{n}").Border(3, p.Line).Fill("#e9dfc8").WithStyle("overflow", "clip").Add(
            Box(0, 0, 786, 282).Fill(p.Tint), Ring(292), Ring(438), Ring(584), Ring(730),
            UI.Container().Size(252, 252).Center().Fill(p.Accent).Round("126px").WithStyle("opacity", "0.75"),
            Text($"{cat.ToString().ToUpperInvariant()} · {Souls(Pool.Prices[tier - 1])} DRAW", 13, p.Caption, null, 2).At(17, 7),
            Text("MIDDLE CARD WINS", 13, p.Caption, null, 2).WithStyles(("horizontal-align", "right"), ("margin-top", "7px"), ("margin-right", "17px")),
            // tall enough that the winner can grow without being cut off
            Box(19, 22, 748, 238, $"win{n}").WithStyle("overflow", "clip").Add(Strip(n, 0, cards)),
            Pointer("top"), Pointer("bottom"));
    }

    private static UIContainer Pointer(string edge) =>
        UI.Container().Size(48, 20).WithStyles(("horizontal-align", "center"), ("vertical-align", edge), ("overflow", "clip")).Add(
            Box(0, 0, 26, 26).Fill(Black).WithStyles(("horizontal-align", "center"), ("vertical-align", edge), ("transform", $"translateY({(edge == "top" ? -13 : 13)}px) rotateZ(45deg)")));

    public static string StripId(int n, int spin) => $"strip{n}_{spin}";

    public static UIContainer Strip(int n, int spin, IReadOnlyList<PoolItem> cards)
    {
        var strip = UI.Horizontal(StripId(n, spin)).Size(cards.Count * Reel.Step, 238).WithStyle("transform", "translateX(0px)");
        for (int k = 0; k < cards.Count; k++)
        {
            strip.Add(Face(UI.Container(), cards[k], Reel.CardWidth).WithStyles(("margin-right", Px(Reel.Gap)), ("vertical-align", "center")));
        }
        return strip;
    }

    // ---- the pool: everything in this draw, with what can't come up greyed out ----

    public static string CellId(int n, int index) => $"cell{index}_{n}";

    private static UIContainer TierBox(int n, Category cat, int tier, string title, string count, int cards)
    {
        var p = Of(cat);
        bool dark = tier == 4;
        var box = Box(0, 0, 792, 312, $"pool{n}").Border(tier == 4 ? 2 : tier, dark ? Black : p.Line).Fill(dark ? p.Dark : "#fff4dc38");
        if (tier is 2 or 4) box.Add(Box(4, 4, tier == 4 ? 780 : 780, 300).Border(1, dark ? Cream + "99" : p.Line));
        var last = cards == 0 ? default : CellSpot(Fit(cards).Columns - 1, cards);
        if (last.X + last.W < 28 + 600) // no room beside the cards otherwise
            box.Add(Box(610, 92, 150, 150).Art(TabIcon(cat), "contain").WithStyles(("opacity", dark ? "0.3" : "0.17"), ("wash-color", dark ? p.Accent : p.Caption)));
        box.Add(
            Text(title, 21, dark ? Cream : p.Caption).At(474, 9),
            Text(count, 13, dark ? Cream : p.Caption, null, 1, Body).WithStyles(("horizontal-align", "right"), ("margin-top", "15px"), ("margin-right", "18px")));
        return box;
    }

    /// <summary>Where a pool card sits on the page, for the highlight ring: left, top, width, height.</summary>
    public static (double X, double Y, double W, double H) CellSpot(int index, int count)
    {
        var (cols, w) = Fit(count);
        double h = Math.Round(w * 128 / 82);
        int rows = (count + cols - 1) / cols;
        double top = (GridH - rows * h - (rows - 1) * 4) / 2;
        return (28 + GridX + index % cols * (w + 4), 426 + GridY + top + index / cols * (h + 4), w, h);
    }

    private static (int Columns, double Width) Fit(int count)
    {
        // One row or two, whichever gives the bigger card.
        (int, double) With(int rows)
        {
            int cols = (count + rows - 1) / rows;
            return (cols, Math.Floor(Math.Min((GridW - (cols - 1) * 4.0) / cols, (GridH - (rows - 1) * 4.0) / rows * 82 / 128)));
        }
        var one = With(1); var two = With(2);
        return one.Item2 >= two.Item2 ? one : two;
    }

    private static UIContainer Grid<T>(IReadOnlyList<T> items, Func<T, int, double, UINode> cell)
    {
        var (cols, w) = Fit(items.Count);
        double first = CellSpot(0, items.Count).Y - 426;
        var grid = UI.Vertical().At(GridX, first).WithStyle("width", Px(GridW));
        for (int i = 0; i < items.Count; i += cols)
        {
            var row = UI.Horizontal().WithStyle("margin-bottom", "4px");
            for (int k = i; k < Math.Min(i + cols, items.Count); k++) row.Add(cell(items[k], k, w).WithStyle("margin-right", "4px"));
            grid.Add(row);
        }
        return grid;
    }

    /// <param name="won">The item the last spin gave, marked as the player's.</param>
    public static UIContainer PoolBox(int n, Category cat, int tier, IReadOnlyList<(PoolItem Item, Excluded Why)> items, string? won)
    {
        int open = items.Count(i => i.Why == Excluded.No);
        string count = open == 0 ? "NOTHING LEFT TO WIN" : open == items.Count ? $"{open} ITEMS · 1 IN {open} EACH" : $"{open} OF {items.Count} ITEMS · 1 IN {open} EACH";
        return TierBox(n, cat, tier, $"TIER {tier}", count, items.Count).Add(Grid(items, (x, k, w) =>
        {
            var card = Face(UI.Container(), x.Item, w, x.Why != Excluded.No && x.Item.Id != won);
            if (x.Why == Excluded.No) return card.WithTransition("pre-transform-scale2d", "0.12s", "ease-out").WithHoverStyles(("pre-transform-scale2d", "1.12"), ("z-index", "10"));
            if (x.Item.Id == won) card.WithStyles(("box-shadow", $"0px 0px 0px 4px {Mint}"), ("transform", "rotateZ(-2deg)"));
            string why = x.Item.Id == won ? "YOURS" : x.Why switch { Excluded.Owned => "OWNED", Excluded.NotForHero => "NOT FOR YOUR HERO", Excluded.ActivesFull => "ACTIVES FULL", _ => "NO ABILITY FITS" };
            var tag = Text(why, Math.Clamp(w * .125, 9, 13), x.Item.Id == won ? Mint : Cream).WithStyles(("horizontal-align", "center"), ("margin-top", Px(x.Item.Id == won ? -6 : w * .4)), ("max-width", Px(w)), ("text-align", "center"),
                ("background-color", Black), ("padding", "3px 5px 2px 5px"));
            return UI.Container().Size(w, Math.Round(w * 128 / 82)).Add(card, tag);
        }));
    }

    public static UIContainer ScrapBox(int n, Category cat, IReadOnlyList<PoolItem> items)
    {
        var box = TierBox(n, cat, 1, "SCRAP", "CLICK ONE TWICE · NO REFUND", items.Count);
        return items.Count == 0
            ? box.Add(Text("YOU HAVE NOTHING TO SCRAP", 24, Of(cat).Caption, null, 1).Center())
            : box.Add(Grid(items, (x, k, w) => Face(UI.Button(CellId(n, k), "").OnClick("scrap", x.Id), x, w)
                .WithTransition("pre-transform-scale2d", "0.12s", "ease-out").WithHoverStyles(("pre-transform-scale2d", "1.08"), ("z-index", "10"))));
    }

    // ---- what the slip says ----

    private static UIContainer Result(int n) => UI.Vertical($"res{n}").Size(324, 380);
    private static UILabel Line(string text, double size, string color, double top = 0, double spacing = 0) =>
        Text(text, size, color, null, spacing).WithStyles(("horizontal-align", "center"), ("text-align", "center"), ("margin-top", Px(top)), ("max-width", "296px"));

    public static UIContainer Waiting(int n, string top, string title, string note) =>
        Result(n).Add(Line(top, 14, Ink, 14, 4),
            UI.Container().Size(232, 228).WithStyle("horizontal-align", "center").Add(
                UI.Container().Size(232, 228).Art(Star, "contain").WithStyles(("wash-color", Ink), ("opacity", "0.13")),
                UI.Container($"ask_{n}").Size(112, 175).Center().Fill(Paper).Round("8px").WithStyles(("border", $"3px dashed {Ink}"), ("transform", "rotateZ(-4deg)"))
                    .WithTransition("transform", "0.45s", "ease-in-out").Add(Text("?", 64, Ink).Center())),
            Line(title, 26, Ink, 2), Line(note, 14, "#3a2a14", 4, 1));

    public static UIContainer Won(int n, Spin spin, string? ability)
    {
        var i = spin.Item;
        var p = Of(i.Category);
        var card = Face(UI.Container($"got_{n}"), i, 122).Center().WithStyles(("transform", "rotateZ(-4deg)"), ("box-shadow", "0px 5px 12px #00000080"), ("pre-transform-scale2d", "0.4"), ("opacity", "0"));
        if (spin.Corrupted) card.Add(Box(0, 0, 122, 122).Art(CorruptedFrame(i.Active)));
        var r = Result(n).Add(Line("YOU GOT", 14, Ink, 10, 4),
            UI.Container().Size(232, 220).WithStyle("horizontal-align", "center").Add(
                UI.Container($"star_{n}").Size(232, 220).Art(Star, "contain").WithStyles(("wash-color", spin.Corrupted ? Red : p.Accent), ("pre-transform-scale2d", "0.2"), ("transform", "rotateZ(-50deg)")),
                card),
            Line(i.Name.ToUpperInvariant(), i.Name.Length > 18 ? 22 : 27, Ink, 2),
            Line($"{i.Category.ToString().ToUpperInvariant()} · {Souls(spin.Price)} SOULS", 14, p.Caption, 2, 1));
        if (ability != null) r.Add(Line($"IMBUED INTO {ability.ToUpperInvariant()}", 13, "#5a3a8a", 3, 1));
        if (spin.Corrupted)
            r.Add(UI.Horizontal($"stamp_{n}").WithStyles(("horizontal-align", "center"), ("margin-top", "9px"), ("padding", "5px 12px 4px 9px"), ("border", $"3px solid {Red}"),
                    ("transform", "rotateZ(-3deg)"), ("pre-transform-scale2d", "2.4"), ("opacity", "0")).Add(
                Box(0, 0, 22, 22).Art(CorruptedIcon, "contain").WithStyles(("wash-color", Red), ("margin-right", "8px"), ("vertical-align", "center")),
                Text("CORRUPTED", 20, Red, null, 3).WithStyle("vertical-align", "center")));
        return r;
    }

    public static UIContainer Refunded(int n, Spin spin) =>
        Result(n).Add(Line("SOULS RETURNED", 14, Red, 40, 3),
            Line($"{spin.Item.Name.ToUpperInvariant()} COULDN'T BE GIVEN", 24, Ink, 60),
            Line($"Your {Souls(spin.Price)} souls are back. Free an item slot, then spin again.", 15, "#3a2a14", 14));

    public static UIContainer ChooseAbility(int n, Spin spin, IReadOnlyList<(int Slot, string Name, string? Icon)> abilities, int seconds)
    {
        var r = Result(n).Add(Line("YOU GOT", 14, Ink, 10, 4), Line(spin.Item.Name.ToUpperInvariant(), 27, Ink, 2),
            Line("Pick the ability it goes into", 15, "#5a3a8a", 2));
        if (spin.Corrupted) r.Add(Line("CORRUPTED", 16, Red, 2, 3));
        foreach (var a in abilities)
        {
            var b = UI.Button($"ab{n}_{a.Slot}", "").OnClick("ability", spin.Id.ToString(), a.Slot.ToString()).Size(284, 54)
                .WithStyles(("horizontal-align", "center"), ("margin-top", "8px"), ("background-color", Black), ("border", "2px solid #5a3a8a"))
                .WithHoverStyles(("background-color", "#5a3a8a"), ("border", $"2px solid {Mint}"));
            if (a.Icon != null) b.Add(UI.Image("", a.Icon).At(6, 4).Size(42, 42));
            r.Add(b.Add(Text(a.Name.ToUpperInvariant(), 17, Cream).WithStyles(("margin-left", "60px"), ("vertical-align", "center"), ("max-width", "190px")),
                Text((a.Slot + 1).ToString(), 17, Mint).WithStyles(("horizontal-align", "right"), ("vertical-align", "center"), ("margin-right", "12px"))));
        }
        return r.Add(Line($"The first one is used after {seconds} seconds", 12.5, "#3a2a14", 10));
    }

    /// <summary>
    /// Panorama cuts children off at their parent's edge unless told otherwise, which would clip every card that grows,
    /// tilts or casts a shadow. Everything that doesn't clip on purpose is told otherwise here, in one place.
    /// </summary>
    public static T Open<T>(T node) where T : UINode
    {
        if (node.Children.Count > 0 && !node.Styles.Exists(s => s.Name == "overflow")) node.WithStyle("overflow", "noclip");
        foreach (var child in node.Children) Open(child);
        return node;
    }
}
