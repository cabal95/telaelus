using System.Linq;
using Telaelus.Bots.Bot;

namespace Telaelus.Bots.Tests;

public class BotRandomTests
{
    [Fact]
    public void StreamsOfOneSeedDiffer()
    {
        var random = new BotRandom(7);
        int[] ties = Enumerable.Range(0, 10).Select(_ => random.Stream(BotStream.Ties).Next(1000)).ToArray();
        int[] order = Enumerable.Range(0, 10).Select(_ => random.Stream(BotStream.Order).Next(1000)).ToArray();
        Assert.NotEqual(ties, order);
    }

    [Fact]
    public void DrawingFromOneStreamNeverShiftsAnother()
    {
        var quiet = new BotRandom(7);
        var busy = new BotRandom(7);
        for (int i = 0; i < 50; i++)
        {
            busy.Stream(BotStream.Ties).Next();
        }
        int[] expected = Enumerable.Range(0, 10).Select(_ => quiet.Stream(BotStream.Explore).Next(1000)).ToArray();
        int[] actual = Enumerable.Range(0, 10).Select(_ => busy.Stream(BotStream.Explore).Next(1000)).ToArray();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void SameSeedSameSequenceOtherSeedOtherSequence()
    {
        int[] Draw(int seed)
        {
            var random = new BotRandom(seed);
            return Enumerable.Range(0, 10).Select(_ => random.Stream(BotStream.Ties).Next(1000)).ToArray();
        }
        Assert.Equal(Draw(3), Draw(3));
        Assert.NotEqual(Draw(3), Draw(4));
    }

    [Fact]
    public void ThresholdFactorsStayInRange()
    {
        for (int seed = 1; seed <= 200; seed++)
        {
            BotSettings drawn = new BotSettings().Drawn(new BotRandom(seed));
            Assert.All(drawn.Factors.Values, factor => Assert.InRange(factor, 0.75, 1.25));
            Assert.InRange(drawn.ShedLimit, 1, 4);
            Assert.InRange(drawn.StorageLookahead, 1, 4);
        }
    }
}
