using System;
using Telaelus.Bots.Run;

namespace Telaelus.Bots.Tests;

public class SeedListTests
{
    [Fact]
    public void ParsesRangesAndCommas()
    {
        Assert.Equal(new[]
        {
            1,
            2,
            3,
            4
        }, SeedList.Parse("1-4"));
        Assert.Equal(new[]
        {
            3,
            7,
            10,
            11,
            12
        }, SeedList.Parse("3,7,10-12"));
        Assert.Equal(24, SeedList.Parse("1-24").Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("5-2")]
    [InlineData("1,,2")]
    [InlineData("1-x")]
    public void RejectsBadLists(string text)
    {
        Assert.Throws<FormatException>(() => SeedList.Parse(text));
    }

    [Fact]
    public void EveryWorldRunsWithEveryBotSeed()
    {
        Assert.Equal(new[]
        {
            (1, 1),
            (1, 2),
            (2, 1),
            (2, 2),
            (3, 1),
            (3, 2)
        }, SeedList.Pairs(SeedList.Parse("1-3"), SeedList.Parse("1-2")));
    }
}
