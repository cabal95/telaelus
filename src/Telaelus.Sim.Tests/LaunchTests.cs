using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class LaunchTests
{
    private static void SeedBill(Simulation sim, float less = 0f)
    {
        foreach (ResourceAmount cost in Simulation.LaunchCost)
        {
            sim.Debug.SeedStockpile(cost.Type, cost.Amount);
        }
        sim.Debug.SeedStockpile(ResourceType.HullSection, -less);
    }

    [Fact]
    public void Launch_NeedsTheWholeBill_AndAShipyard()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        SeedBill(sim, less: 1f);
        Building shipyard = sim.Debug.PlaceBuilding(BuildingType.Shipyard, 44, 12, Facing.North);
        Assert.True(shipyard.Online);
        Assert.False(sim.LaunchBillMet);
        Assert.False(sim.CanLaunchShip());

        sim.Debug.SeedStockpile(ResourceType.HullSection, 1f);
        Assert.True(sim.CanLaunchShip());

        // Switched off, or with no Shipyard, there is nowhere to launch from.
        sim.SetBuildingEnabled(shipyard.Id, false);
        Assert.True(sim.LaunchBillMet);
        Assert.Null(sim.LaunchShipyard);
        Assert.False(sim.TryLaunchShip());
        Assert.Equal(0, sim.ShipsLaunched);
    }

    [Fact]
    public void Launch_ConsumesTheBillAndCountsTheShip()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        SeedBill(sim);
        sim.Debug.SeedStockpile(ResourceType.RocketFuel, 100f);
        sim.Debug.PlaceBuilding(BuildingType.Shipyard, 44, 12, Facing.North);

        Assert.True(sim.TryLaunchShip());

        Assert.Equal(1, sim.ShipsLaunched);
        Assert.Equal(100f, SimTestHelpers.Stock(sim, ResourceType.RocketFuel));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.HullSection));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Engine));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.ControlModule));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.LiquidOxygen));
    }

    [Fact]
    public void EndToEnd_FieldsReachTheLaunchFuel_ThroughTheRefiningChain_HaulingByHand()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();

        // Fields west of the HQ: Iron Ore, Coal, and two Crude Oil seeps; a pond for the pumps.
        sim.Debug.PlaceField(ResourceType.IronOre, 8, 6, 300f);
        sim.Debug.PlaceField(ResourceType.Coal, 8, 9, 1600f);
        sim.Debug.PlaceField(ResourceType.CrudeOil, 11, 9, 1000f);
        sim.Debug.PlaceField(ResourceType.CrudeOil, 11, 12, 1000f);
        sim.Debug.SetTerrain(14, 5, TerrainType.ShallowWater);
        sim.Debug.SetTerrain(14, 6, TerrainType.ShallowWater);
        sim.Debug.SetTerrain(14, 7, TerrainType.ShallowWater);

        // Collectors: a Mine on the Iron Ore, two on the Coal, an Oil Well at each seep. The chain:
        // a Smelter for Iron; two Refineries for Kerosene; three Electrolyzers (two on Hydrogen, one
        // on Liquid Oxygen); two Fuel Plants for Rocket Fuel; four Pumping Stations (40 Water) for their
        // 22 Water; five Burner Generators on Coal (along the north edge, 175) for the 155 Power all of
        // them draw; three Tank Farms for the fluids.
        // Collectors never deliver on their own, so the player walks round every 20 seconds.
        SimTestHelpers.Burners(sim, 5);
        (BuildingType Type, int X, int Z)[] placements =
        {
            (BuildingType.Mine, 26, 24),
            (BuildingType.Mine, 26, 36),
            (BuildingType.Mine, 36, 36),
            (BuildingType.OilWell, 42, 30),
            (BuildingType.OilWell, 44, 42),
            (BuildingType.Smelter, 42, 8),
            (BuildingType.Refinery, 50, 8),
            (BuildingType.Refinery, 58, 8),
            (BuildingType.FuelPlant, 66, 8),
            (BuildingType.FuelPlant, 74, 8),
            (BuildingType.Electrolyzer, 50, 34),
            (BuildingType.Electrolyzer, 58, 34),
            (BuildingType.Electrolyzer, 66, 34),
            (BuildingType.WaterPump, 50, 20),
            (BuildingType.WaterPump, 50, 26),
            (BuildingType.WaterPump, 60, 20),
            (BuildingType.WaterPump, 60, 26),
            (BuildingType.TankFarm, 50, 44),
            (BuildingType.TankFarm, 56, 44),
            (BuildingType.TankFarm, 62, 44)
        };
        foreach ((BuildingType type, int x, int z) in placements)
        {
            int level = type == BuildingType.WaterPump ? 2 : 1;
            Building building = sim.Debug.PlaceBuilding(type, x, z, SimTestHelpers.FirstFacing(sim, type, x, z), level);
            if (building.Queues)
            {
                SimTestHelpers.Order(sim, building);
            }
        }
        Building oxygen = sim.Buildings.Last(b => b.Type == BuildingType.Electrolyzer);
        Assert.True(sim.SetRecipe(oxygen.Id, 1));
        // The HQ's coverage reaches all but the two westmost Mines; one Small Hub (center (36, 30),
        // 56.6 from the HQ's) covers those.
        sim.Debug.PlaceBuilding(BuildingType.SmallHub, 34, 28, Facing.North);
        Assert.All(SimTestHelpers.Placed(sim).Where(b => !b.Def.IsHub), b => Assert.True(b.Online, $"{b.Type} at ({b.AnchorX}, {b.AnchorZ}) is offline"));

        List<Building> collectors = SimTestHelpers.Placed(sim).Where(b => b.Def.IsExtractor).ToList();
        const double MaxSeconds = 4000;
        double seconds = 0;
        bool Fuelled() => SimTestHelpers.Stock(sim, ResourceType.RocketFuel) >= 500f && SimTestHelpers.Stock(sim, ResourceType.LiquidOxygen) >= 200f;
        while (!Fuelled() && seconds < MaxSeconds)
        {
            SimTestHelpers.Seconds(sim, 20.0);
            seconds += 20.0;
            foreach (Building collector in collectors)
            {
                SimTestHelpers.CollectByHand(sim, collector);
            }
        }

        Assert.True(Fuelled(), $"no launch fuel after {seconds} seconds of play: fuel {SimTestHelpers.Stock(sim, ResourceType.RocketFuel)}, oxygen {SimTestHelpers.Stock(sim, ResourceType.LiquidOxygen)}, iron {SimTestHelpers.Stock(sim, ResourceType.Iron)}, kerosene {SimTestHelpers.Stock(sim, ResourceType.Kerosene)}, hydrogen {SimTestHelpers.Stock(sim, ResourceType.Hydrogen)}, crude {SimTestHelpers.Stock(sim, ResourceType.CrudeOil)}, coal {SimTestHelpers.Stock(sim, ResourceType.Coal)}; "
            + string.Join("; ", SimTestHelpers.Placed(sim).Select(b => $"{b.Type} {b.Online} {sim.BuildingStatusOf(b).IdleReason} out {b.OutputCount}")));
    }
}
