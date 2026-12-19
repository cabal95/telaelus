using Godot;
using Telaelus.Bots.Bot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using SimPlacement = Telaelus.Sim.Planets.Buildings.Placement;

namespace Telaelus.Bots.Tests;

public class PlacementTests
{
    private static readonly Vector3 Middle = new(32f, 0f, 32f);

    [Fact]
    public void AFoundSpotCanBePlacedAndKeepsItsClearRing()
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.PlaceBuilding(BuildingType.Smelter, 22, 22, Facing.South);

        Spot? spot = Bot.Placement.Find(sim, new BotRandom(1), BuildingType.Mine, Middle, 20f, requireOnline: false);

        Assert.NotNull(spot);
        Spot found = spot!.Value;
        Assert.True(sim.CanPlace(BuildingType.Mine, found.X, found.Z, found.Facing));
        Assert.True(Bot.Placement.ClearRing(sim, BuildingDefs.For(BuildingType.Mine), found));
    }

    [Fact]
    public void AnExtractorsSpotHasItsFieldInRange()
    {
        var sim = new Simulation(WorldSettings.Empty);
        ResourceField field = sim.Debug.PlaceField(ResourceType.IronOre, 8, 8);
        BuildingDef mine = BuildingDefs.For(BuildingType.Mine);

        Spot? spot = Bot.Placement.Find(sim, new BotRandom(1), BuildingType.Mine, field.Center, 12f, requireOnline: false,
            (_, center) => Simulation.DistanceToField(center, field) <= mine.WorkRadius);

        Assert.NotNull(spot);
        Vector3 center = mine.Center(spot!.Value.X, spot.Value.Z, spot.Value.Facing);
        Assert.True(Simulation.DistanceToField(center, field) <= mine.WorkRadius);
    }

    [Fact]
    public void AWaterPumpGoesBesideAPond()
    {
        var sim = new Simulation(WorldSettings.Empty);
        for (int x = 6; x <= 7; x++)
        {
            for (int z = 6; z <= 7; z++)
            {
                sim.Debug.SetTerrain(x, z, TerrainType.ShallowWater);
            }
        }
        Spot? spot = Bot.Placement.Find(sim, new BotRandom(1), BuildingType.WaterPump, Middle, 40f, requireOnline: false);

        Assert.NotNull(spot);
        Assert.Equal(SimPlacement.FacingWater, BuildingDefs.For(BuildingType.WaterPump).Placement);
        Assert.True(sim.CanPlace(BuildingType.WaterPump, spot!.Value.X, spot.Value.Z, spot.Value.Facing));
    }

    [Fact]
    public void NothingFitsReportsNone()
    {
        var sim = new Simulation(WorldSettings.Empty);
        // No sand anywhere: a Sand Collector has no spot.
        Assert.Null(Bot.Placement.Find(sim, new BotRandom(1), BuildingType.SandCollector, Middle, 40f, requireOnline: false));
    }
}
