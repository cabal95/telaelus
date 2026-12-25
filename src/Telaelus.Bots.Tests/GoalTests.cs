using System;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

public class GoalTests
{
    [Fact]
    public void ParsesEachKind()
    {
        Assert.Equal(new LaunchGoal(), Goal.Parse("launch"));
        Assert.Equal(new TierGoal(3), Goal.Parse("tier:3"));
        Assert.Equal(new ItemGoal(ResourceType.Steel, 100), Goal.Parse("item:Steel:100"));
        Assert.Equal(new BuildingGoal(BuildingType.Smelter, 2), Goal.Parse("building:Smelter:2"));
        Assert.Equal(new BuildingGoal(BuildingType.Smelter, 1), Goal.Parse("building:Smelter"));
    }

    [Theory]
    [InlineData("item:Iron Ore:5")]
    [InlineData("item:ironore:5")]
    [InlineData("item:IronOre:5")]
    [InlineData("item:IRON ORE:5")]
    public void MatchesNamesIgnoringCaseAndSpaces(string text)
    {
        Assert.Equal(new ItemGoal(ResourceType.IronOre, 5), Goal.Parse(text));
    }

    [Fact]
    public void ALevelsDisplayNameNamesThatLevel()
    {
        Assert.Equal(new BuildingGoal(BuildingType.Smelter, 2), Goal.Parse("building:Steel Mill"));
        Assert.Equal(new BuildingGoal(BuildingType.Mine, 2), Goal.Parse("building:deepmine"));
    }

    [Theory]
    [InlineData("bogus")]
    [InlineData("tier:1")]
    [InlineData("tier:5")]
    [InlineData("item:Unobtainium:5")]
    [InlineData("item:Steel:0")]
    [InlineData("item:Steel")]
    [InlineData("building:Castle")]
    [InlineData("building:Mine:4")]
    [InlineData("building:Hq")]
    public void RejectsBadGoals(string text)
    {
        Assert.Throws<FormatException>(() => Goal.Parse(text));
    }

    [Fact]
    public void TextRoundTrips()
    {
        foreach (string text in new[]
            {
                "launch",
                "tier:2",
                "item:Steel:100",
                "building:Smelter:2"
            })
        {
            Assert.Equal(text, Goal.Parse(text).ToString());
        }
    }
}
