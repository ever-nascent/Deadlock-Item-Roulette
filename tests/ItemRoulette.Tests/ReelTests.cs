using Xunit;

namespace ItemRoulette.Tests;

public class ReelTests
{
    private static readonly Pool Pool = Pool.Load();

    [Fact]
    public void The_strip_starts_with_what_is_on_screen_and_ends_on_the_winner()
    {
        foreach (var c in Enum.GetValues<Category>())
            for (int t = 1; t <= 4; t++)
                for (int seed = 0; seed < 50; seed++)
                {
                    var random = new Random(seed);
                    var pool = Pool.Draw(c, t);
                    var visible = Reel.Shuffle(pool, random);
                    var winner = pool[random.Next(pool.Count)];
                    var reel = new Reel(visible, winner, pool, random);
                    Assert.Equal(Reel.Length, reel.Cards.Count);
                    Assert.Equal(visible, reel.Cards.Take(5));
                    Assert.Same(winner, reel.Cards[Reel.Winner]);
                    Assert.Equal(5, reel.Cards.Skip(Reel.Winner - 2).Take(5).Distinct().Count());
                    // The first stop still has the winner under the pointer, so the settle never changes the result.
                    Assert.InRange(Math.Abs(reel.FirstStop - Reel.Travel), 0, Reel.CardWidth / 2 - 10);
                }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Works_when_almost_everything_is_owned(int left)
    {
        var pool = Pool.Draw(Category.Weapon, 1).Take(left).ToList();
        var random = new Random(1);
        var reel = new Reel(Reel.Shuffle(pool, random), pool[^1], pool, random);
        Assert.Equal(Reel.Length, reel.Cards.Count);
        Assert.Same(pool[^1], reel.Cards[Reel.Winner]);
    }

    [Theory]
    [InlineData(4.0)]
    [InlineData(0.9)]
    public void Ticks_slow_down_and_end_on_the_winner(double seconds)
    {
        var pool = Pool.Draw(Category.Spirit, 4);
        var random = new Random(3);
        var ticks = new Reel(Reel.Shuffle(pool, random), pool[0], pool, random).Ticks(seconds, 0.11).ToList();
        Assert.Equal(Reel.Winner, ticks[^1].Card);
        Assert.True(ticks[^1].At <= seconds);
        Assert.Equal(ticks.OrderBy(t => t.At), ticks);
        if (seconds == 4) Assert.True(ticks[^1].At - ticks[^2].At > 2 * (ticks[1].At - ticks[0].At), "it should slow down");
    }
}
