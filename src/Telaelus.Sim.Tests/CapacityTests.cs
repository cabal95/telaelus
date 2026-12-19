using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class CapacityTests
{
    /// <summary>
    /// The empty map with a pond at map cell (17, 6) (fine x 68..71, z 24..27), south-west of the HQ
    /// and in its coverage.
    /// </summary>
    private static Simulation EmptyMap()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.SetTerrain(17, 6, TerrainType.ShallowWater);
        return sim;
    }

    private static CapacityReading Water(Simulation sim)
    {
        return sim.Capacity(CapacityType.Water);
    }

    [Fact]
    public void WaterSupplyAndDemand_CountOnlyOnlineSwitchedOnBuildings()
    {
        Simulation sim = EmptyMap();
        Building pump = sim.Debug.PlaceBuilding(BuildingType.WaterPump, 66, 18, Facing.South);
        Building refinery = sim.Debug.PlaceBuilding(BuildingType.Refinery, 56, 8, Facing.North);
        sim.Debug.SetTerrain(2, 22, TerrainType.ShallowWater);
        Building farPump = sim.Debug.PlaceBuilding(BuildingType.WaterPump, 8, 82, Facing.South);
        SimTestHelpers.Ticks(sim, 1);

        Assert.True(pump.Online);
        Assert.True(refinery.Online);
        Assert.False(farPump.Online);
        Assert.Equal(new CapacityReading(4f, 2f, 1f, CapacityState.Normal), Water(sim));

        sim.SetBuildingEnabled(pump.Id, false);
        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(new CapacityReading(0f, 2f, 0f, CapacityState.Blackout), Water(sim));
    }

    [Fact]
    public void TheRefinery_StopsWithoutWater()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.CrudeOil, 5f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 5f);
        // Somewhere to store the Kerosene: a processor has no buffer to make it into.
        sim.Debug.PlaceBuilding(BuildingType.TankFarm, 40, 0, Facing.North);
        Building refinery = sim.Debug.PlaceBuilding(BuildingType.Refinery, 56, 8, Facing.North);
        SimTestHelpers.Order(sim, refinery);
        sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 72, 8, Facing.North);
        SimTestHelpers.Seconds(sim, 10.0);

        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Blackout: Water"), sim.BuildingStatusOf(refinery));
        Assert.Equal(0f, SimTestHelpers.Gathered(sim, ResourceType.Kerosene));
        Assert.Equal(5f, SimTestHelpers.Stock(sim, ResourceType.CrudeOil));

        sim.Debug.PlaceBuilding(BuildingType.WaterPump, 62, 24, Facing.East);
        SimTestHelpers.Seconds(sim, 8.5);
        Assert.Equal(1f, SimTestHelpers.Gathered(sim, ResourceType.Kerosene));
    }

    [Fact]
    public void AConsumerOfTwoTypes_RunsAtTheSlower()
    {
        // Power plenty (four generators, 140 against 125); Water 10 against 8, a brownout: 0.75.
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.CrudeOil, 10f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 10f);
        sim.Debug.PlaceBuilding(BuildingType.TankFarm, 40, 0, Facing.North);
        var refineries = new Building[5];
        for (int i = 0; i < 5; i++)
        {
            refineries[i] = sim.Debug.PlaceBuilding(BuildingType.Refinery, 32 + 8 * i, 8, Facing.North);
            SimTestHelpers.Order(sim, refineries[i]);
        }
        SimTestHelpers.Burners(sim, 4);
        // The pond at map cell (17, 6) is fine x 68..71, z 24..27: one pump above it, one beside it.
        sim.Debug.PlaceBuilding(BuildingType.WaterPump, 66, 18, Facing.South);
        sim.Debug.PlaceBuilding(BuildingType.WaterPump, 62, 24, Facing.East);
        Assert.All(SimTestHelpers.Placed(sim), b => Assert.True(b.Online));
        SimTestHelpers.Ticks(sim, 1);

        Assert.Equal(CapacityState.Normal, sim.Capacity(CapacityType.Power).State);
        Assert.Equal(new CapacityReading(8f, 10f, 0.75f, CapacityState.Brownout), Water(sim));

        // Two seconds of work at three quarters speed is a second and a half of progress.
        SimTestHelpers.Seconds(sim, 2.0);
        Assert.Equal(1.5f, refineries[0].Progress, 1);
    }

    [Fact]
    public void APoweredProvider_SuppliesAtItsPowerSpeed_AndNothingInAPowerBlackout()
    {
        // Five Refineries (100) and an Advanced Pumping Station (10) on three Burner Generators (105):
        // 110 / 105, a brownout, so power runs at 0.75.
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 10f);
        for (int i = 0; i < 5; i++)
        {
            sim.Debug.PlaceBuilding(BuildingType.Refinery, 32 + 8 * i, 8, Facing.North);
        }
        Building[] burners = SimTestHelpers.Burners(sim, 3);
        sim.Debug.PlaceBuilding(BuildingType.WaterPump, 66, 18, Facing.South, 3);
        Assert.All(SimTestHelpers.Placed(sim), b => Assert.True(b.Online));
        SimTestHelpers.Ticks(sim, 1);

        Assert.Equal(0.75f, sim.Capacity(CapacityType.Power).Speed);
        Assert.Equal(12f, Water(sim).Supply, 3);
        Assert.Equal(10f, Water(sim).Demand);

        foreach (Building burner in burners)
        {
            sim.SetBuildingEnabled(burner.Id, false);
        }
        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(CapacityState.Blackout, sim.Capacity(CapacityType.Power).State);
        Assert.Equal(0f, Water(sim).Supply);
        Assert.Equal(CapacityState.Blackout, Water(sim).State);
    }

    [Fact]
    public void WaterProviders_FaceWaterWithTheirFront()
    {
        Simulation sim = EmptyMap();
        // Map cell (5, 5) is a pond: fine cells x 20..23, z 20..23.
        sim.Debug.SetTerrain(5, 5, TerrainType.ShallowWater);

        // West of the pond, only facing East puts the front on the water.
        Assert.True(sim.CanPlace(BuildingType.WaterPump, 14, 20, Facing.East));
        Assert.False(sim.CanPlace(BuildingType.WaterPump, 14, 20, Facing.North));
        Assert.False(sim.CanPlace(BuildingType.WaterPump, 14, 20, Facing.South));
        Assert.False(sim.CanPlace(BuildingType.WaterPump, 14, 20, Facing.West));
        // South of it, facing North; half the front on the water is enough.
        Assert.True(sim.CanPlace(BuildingType.WaterPump, 21, 24, Facing.North));
        Assert.False(sim.CanPlace(BuildingType.WaterPump, 21, 24, Facing.South));
        Assert.True(sim.CanPlace(BuildingType.WaterPump, 14, 22, Facing.East));
        // Corner to corner faces nothing, a cell away neither, and never on the water itself.
        foreach (Facing facing in new[] { Facing.North, Facing.East, Facing.South, Facing.West })
        {
            Assert.False(sim.CanPlace(BuildingType.WaterPump, 14, 24, facing));
            Assert.False(sim.CanPlace(BuildingType.WaterPump, 13, 20, facing));
            Assert.False(sim.CanPlace(BuildingType.WaterPump, 20, 20, facing));
        }

        // A river channel counts too: a river through map cell (10, 5), channel x 41..42.
        sim.Debug.SetFeature(10, 4, MapFeature.River, Facing.South);
        sim.Debug.SetFeature(10, 5, MapFeature.River, Facing.South);
        sim.Debug.SetFeature(10, 6, MapFeature.River, Facing.South);
        Assert.True(sim.IsRiverChannel(41, 21));
        Assert.True(sim.CanPlace(BuildingType.WaterPump, 35, 20, Facing.East));
        Assert.False(sim.CanPlace(BuildingType.WaterPump, 35, 20, Facing.North));

        // In a lake's inside corner (water north and east of it) either water side works.
        sim.Debug.SetTerrain(4, 5, TerrainType.ShallowWater);
        sim.Debug.SetTerrain(5, 6, TerrainType.ShallowWater);
        Assert.True(sim.CanPlace(BuildingType.WaterPump, 14, 24, Facing.North));
        Assert.True(sim.CanPlace(BuildingType.WaterPump, 14, 24, Facing.East));
        Assert.False(sim.CanPlace(BuildingType.WaterPump, 14, 24, Facing.South));
        Assert.False(sim.CanPlace(BuildingType.WaterPump, 14, 24, Facing.West));

        for (int level = 1; level <= BuildingDefs.Levels(BuildingType.WaterPump); level++)
        {
            Assert.Equal(Placement.FacingWater, BuildingDefs.For(BuildingType.WaterPump, level).Placement);
        }
    }
}
