using DeadworksManaged.Api.UI;

namespace ItemRoulette;

/// <summary>Colours, fonts and the game's own art. Everything here ships with Deadlock, so players download nothing.</summary>
internal static class Theme
{
    public const string Ink = "#1a1510", Black = "#110d09", Cream = "#ece2ca", Paper = "#eadfc6", Mint = "#9affd6", DimMint = "#64a58c",
        Red = "#b3261a", Short = "#ffb4a4", Tan = "#8a7d69";
    public const string Heading = "'Retail Demo', 'Noto Sans', sans-serif", Body = "Radiance, 'Noto Sans', sans-serif";

    private const string Shop = "s2r://panorama/images/shop/";
    public const string Page = Shop + "catalog/catalog_shop_generic_bg2_psd.vtex";
    public const string Star = Shop + "catalog/backer_star_test_png.vtex";
    public const string PaperTexture = Shop + "catalog/cards/shopitem_papertexture01_psd.vtex";
    public const string TabShape = Shop + "catalog/catalog_shop_tab_shape_psd.vtex";
    public const string TabEdge = Shop + "catalog/catalog_shop_tab_edge_overlay_psd.vtex";
    public const string Soul = "s2r://panorama/images/hud/icons/icon_soul.vsvg";
    public const string CorruptedIcon = "s2r://panorama/images/hud/icons/icon_corrupted_souls.vsvg";

    public static string CorruptedFrame(bool active) => Shop + $"corrupted_items/item_frame_corrupted_{(active ? "active_" : "")}psd.vtex";
    public static string TabIcon(Category c) => Shop + $"catalog/catalog_shop_tab_icon_{Lower(c)}_psd.vtex";
    public static string CardBacker(PoolItem i) => Shop + $"catalog/cards/card_backer_{Lower(i.Category)}_t{i.Tier}_psd.vtex";

    public static string Lower(Category c) => c.ToString().ToLowerInvariant();
    public static string Souls(int n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <param name="Tab">The page's spine and tab.</param>
    /// <param name="Accent">Frames and highlights.</param>
    /// <param name="Line">Box outlines.</param>
    /// <param name="Caption">Small print on the paper.</param>
    /// <param name="Dark">Background of the black tier 4 box.</param>
    /// <param name="PlateText">Item names on the dark tier 4 cards.</param>
    /// <param name="Tint">Laid over the paper so each department has its own page.</param>
    public sealed record Palette(string Tab, string Accent, string Line, string Caption, string Dark, string PlateText, string Tint);

    private static readonly Palette[] Palettes =
    [
        new("#e4b20c", "#cc8932", "#a9731c", "#3a2a14", "#130d07", "#e4c5a1", "#00000000"),
        new("#a5ce3c", "#6dc04b", "#47743f", "#223c1c", "#090d08", "#c2e7cd", "#3c696e40"),
        new("#b866de", "#c878f0", "#684a86", "#352447", "#19131f", "#e3d4f2", "#967dbe40"),
    ];
    public static Palette Of(Category c) => Palettes[(int)c];

    // ---- small builders ----

    /// <summary>A panel at a fixed spot in its parent.</summary>
    public static UIContainer Box(double x, double y, double w, double h, string? id = null) =>
        UI.Container(id).At(x, y).Size(w, h);

    public static T At<T>(this T n, double x, double y) where T : UINode
    {
        if (x != 0) n.WithStyle("margin-left", Px(x));
        if (y != 0) n.WithStyle("margin-top", Px(y));
        return n;
    }

    public static T Size<T>(this T n, double w, double h) where T : UINode => n.WithStyles(("width", Px(w)), ("height", Px(h)));
    public static T Fill<T>(this T n, string color) where T : UINode => n.WithStyle("background-color", color);
    public static T Border<T>(this T n, int px, string color) where T : UINode => n.WithStyle("border", $"{px}px solid {color}");
    public static T Round<T>(this T n, string px) where T : UINode => n.WithStyle("border-radius", px);
    public static T Center<T>(this T n) where T : UINode => n.WithStyles(("horizontal-align", "center"), ("vertical-align", "center"));

    public static T Art<T>(this T n, string path, string size = "100% 100%") where T : UINode =>
        n.WithStyles(("background-image", $"url(\"{path}\")"), ("background-size", size), ("background-repeat", "no-repeat"), ("background-position", "50% 50%"));

    public static UILabel Text(string text, double size, string color, string? id = null, double spacing = 0, string font = Heading)
    {
        var l = UI.Label(id ?? "", text).WithStyles(("font-family", font), ("font-weight", "bold"), ("font-size", Px(size)), ("color", color));
        return spacing > 0 ? l.WithStyle("letter-spacing", Px(spacing)) : l;
    }

    public static string Px(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "px";
}
