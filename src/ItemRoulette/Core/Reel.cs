namespace ItemRoulette;

/// <summary>
/// The card strip for one spin and the moments a card passes the pointer. Pure presentation: the winner is already
/// decided when this is built.
/// </summary>
public sealed class Reel
{
    public const int Length = 30, Winner = 27, Visible = 5;
    public const int CardWidth = 140, Gap = 12, Step = CardWidth + Gap;

    // cubic-bezier control points: a hard kick, then a long slow finish.
    private const double X1 = .12, Y1 = .8, X2 = .14, Y2 = 1;
    public const string Timing = "cubic-bezier( 0.12, 0.8, 0.14, 1.0 )";

    public IReadOnlyList<PoolItem> Cards { get; }
    /// <summary>How far the strip slides so the winner sits exactly in the middle.</summary>
    public const int Travel = (Winner - Visible / 2) * Step;
    /// <summary>Where the slide first stops, a little off centre, before it settles.</summary>
    public int FirstStop { get; }

    /// <param name="visible">The five cards on screen now; the strip starts with them so nothing jumps.</param>
    /// <param name="pool">What the filler cards are drawn from.</param>
    public Reel(IReadOnlyList<PoolItem> visible, PoolItem winner, IReadOnlyList<PoolItem> pool, Random random)
    {
        var cards = new List<PoolItem>(Length);
        cards.AddRange(visible.Take(Visible));
        while (cards.Count < Length) cards.Add(Next(cards, pool, random));

        // The five cards it stops on are all different when the pool is big enough.
        var around = pool.Where(i => i != winner && i != cards[Winner - 3]).OrderBy(_ => random.Next()).ToList();
        int n = 0;
        for (int i = Winner - 2; i <= Winner + 2; i++)
            cards[i] = i == Winner ? winner : around.Count > 0 ? around[n++ % around.Count] : winner;
        Cards = cards;
        FirstStop = Travel + random.Next(-44, 45);
    }

    public static List<PoolItem> Shuffle(IReadOnlyList<PoolItem> pool, Random random)
    {
        var cards = pool.OrderBy(_ => random.Next()).Take(Visible).ToList();
        while (cards.Count is > 0 and < Visible) cards.Add(Next(cards, pool, random));
        return cards;
    }

    private static PoolItem Next(List<PoolItem> cards, IReadOnlyList<PoolItem> pool, Random random)
    {
        if (pool.Count == 1) return pool[0];
        PoolItem next;
        do next = pool[random.Next(pool.Count)]; while (cards.Count > 0 && next == cards[^1]);
        return next;
    }

    /// <summary>When each card reaches the pointer, in seconds, never closer together than <paramref name="minGap"/>.</summary>
    public IEnumerable<(double At, int Card)> Ticks(double seconds, double minGap)
    {
        double last = double.NegativeInfinity;
        for (int card = Visible / 2 + 1; card <= Winner; card++)
        {
            double at = TimeOf((card - Visible / 2 - .5) * Step / FirstStop) * seconds;
            if (at - last < minGap && card < Winner) continue;
            last = at;
            yield return (at, card);
        }
    }

    /// <summary>The share of the time (0-1) after which the slide has covered this share of the distance.</summary>
    internal static double TimeOf(double distance)
    {
        double lo = 0, hi = 1;
        for (int i = 0; i < 40; i++)
        {
            double t = (lo + hi) / 2;
            if (Bezier(t, Y1, Y2) < distance) lo = t; else hi = t;
        }
        return Bezier((lo + hi) / 2, X1, X2);
    }

    private static double Bezier(double t, double a, double b) =>
        3 * (1 - t) * (1 - t) * t * a + 3 * (1 - t) * t * t * b + t * t * t;
}
