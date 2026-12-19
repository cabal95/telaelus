using Telaelus.Bots.Bot;
using Telaelus.Bots.Planning;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

public class MakersTests
{
    [Theory]
    [InlineData(ResourceType.Iron, BuildingType.Smelter, 1)]
    [InlineData(ResourceType.Steel, BuildingType.Smelter, 2)]
    [InlineData(ResourceType.Silicon, BuildingType.Smelter, 3)]
    [InlineData(ResourceType.Charcoal, BuildingType.Kiln, 1)]
    [InlineData(ResourceType.Glass, BuildingType.Glassworks, 1)]
    public void MadeItemsComeFromTheLowestTierAndLevel(ResourceType item, BuildingType type, int level)
    {
        Assert.Equal(new BuildingKey(type, level), Makers.MakerOf(item).Building);
    }

    [Theory]
    [InlineData(ResourceType.IronOre, BuildingType.Mine, 1)]
    [InlineData(ResourceType.Stone, BuildingType.Mine, 1)]
    [InlineData(ResourceType.Wood, BuildingType.LumberCamp, 1)]
    [InlineData(ResourceType.CrudeOil, BuildingType.OilWell, 1)]
    [InlineData(ResourceType.RareEarths, BuildingType.Mine, 2)]
    public void DepositsComeFromTheLowestExtractor(ResourceType deposit, BuildingType type, int level)
    {
        Assert.Equal(new BuildingKey(type, level), Makers.ExtractorFor(deposit));
    }

    [Fact]
    public void APreferenceThatIsNoOptionLeavesTheFirstOption()
    {
        var preferences = new InputPreferences(new[]
        {
            ResourceType.Wood
        });
        var options = new[]
        {
            ResourceType.Coal,
            ResourceType.Charcoal
        };
        Assert.Equal(ResourceType.Coal, preferences.Choose(options));
        Assert.Equal(ResourceType.Charcoal, preferences.With(ResourceType.Charcoal).Choose(options));
    }

    [Fact]
    public void SandIsExtracted_UntilThePlanMakesItInARockCrusher()
    {
        InputPreferences none = InputPreferences.None;
        Assert.True(none.Extracts(ResourceType.Sand));
        Assert.Equal(new BuildingKey(BuildingType.SandPit, 1), none.SourceOf(ResourceType.Sand));

        Assert.True(Fallback.MakeInstead(ResourceType.Sand, none, _ => true, _ => true));
        Assert.False(Fallback.MakeInstead(ResourceType.Sand, none, _ => false, _ => true));
        Assert.False(Fallback.MakeInstead(ResourceType.Sand, none, _ => true, type => type != ResourceType.Stone));
        Assert.False(Fallback.MakeInstead(ResourceType.IronOre, none, _ => true, _ => true));

        InputPreferences made = none.Making(ResourceType.Sand);
        Assert.False(made.Extracts(ResourceType.Sand));
        Assert.Equal(new BuildingKey(BuildingType.RockCrusher, 1), made.SourceOf(ResourceType.Sand));
        Assert.False(Fallback.MakeInstead(ResourceType.Sand, made, _ => true, _ => true));
        Assert.Equal(new[] { "Charcoal", "Sand (made)" }, made.With(ResourceType.Charcoal).Names());
    }
}
