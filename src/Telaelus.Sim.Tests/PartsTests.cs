using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class PartsTests
{
    [Theory]
    [InlineData(BuildingType.Fabricator, "Hull Plate,Steel Beam,Aluminum Frame,Machine Parts,Composite Panel,Magnet,Electric Motor,Armor Plate")]
    [InlineData(BuildingType.ElectronicsWorks, "Copper Wire,Circuit,Insulated Cable,Battery")]
    [InlineData(BuildingType.AssemblyPlant, "Control Module,Thruster Assembly,Fuel Tank,Computer,Heat Shield,Life Support Unit,Sensor Array,Outpost Kit")]
    [InlineData(BuildingType.Shipyard, "Hull Section,Engine,Station Core")]
    public void EachPartsBuilding_RunsItsRecipes(BuildingType type, string names)
    {
        Assert.Equal(names, string.Join(",", Recipes.For(type).Select(r => r.Name)));
    }

    [Fact]
    public void SomeRecipes_MakeTwoUnits()
    {
        Assert.Equal(2f, Recipes.For(BuildingType.ElectronicsWorks)[0].Outputs[0].Amount);
        Assert.Equal(2f, Recipes.For(BuildingType.Kiln, 3)[2].Outputs[0].Amount);
        Assert.Equal(1f, Recipes.For(BuildingType.Fabricator)[0].Outputs[0].Amount);
    }

    [Fact]
    public void ACopperWireCycle_PutsTwoWiresInStorage()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 20f);
        sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 44, 0, Facing.North);
        sim.Debug.SetTerrain(19, 6, TerrainType.ShallowWater);
        sim.Debug.PlaceBuilding(BuildingType.WaterPump, 76, 18, Facing.South);
        sim.Debug.SeedStockpile(ResourceType.Copper, 1f);
        Building works = sim.Debug.PlaceBuilding(BuildingType.ElectronicsWorks, 52, 6, Facing.North);
        SimTestHelpers.Order(sim, works);
        Assert.True(works.Online);

        SimTestHelpers.Seconds(sim, 6.2);

        Assert.Equal(2f, SimTestHelpers.Stock(sim, ResourceType.CopperWire));
    }

    /// <summary>
    /// From tier-1 materials to a launch through every part: five Fabricators (one per part), two
    /// Electronics Works (wire, then circuits), a Tile Kiln, three Assembly Plants, and two
    /// Shipyards (hull sections and the engine), on Burner Generators, with Warehouses for the parts.
    /// The fuel and oxygen are seeded; refining has its own end-to-end test.
    /// </summary>
    [Fact]
    public void EndToEnd_TierOneMaterialsReachALaunch_ThroughTheParts()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        (ResourceType Type, float Amount)[] seeds =
        {
            (ResourceType.Steel, 250f), (ResourceType.Aluminum, 150f), (ResourceType.CarbonFiber, 50f),
            (ResourceType.Rubber, 25f), (ResourceType.Copper, 15f), (ResourceType.Plastic, 15f),
            (ResourceType.Glass, 10f), (ResourceType.Silicon, 50f), (ResourceType.Titanium, 15f),
            (ResourceType.RocketFuel, 500f), (ResourceType.LiquidOxygen, 200f), (ResourceType.Coal, 500f)
        };
        foreach ((ResourceType type, float amount) in seeds)
        {
            sim.Debug.SeedStockpile(type, amount);
        }
        sim.Debug.SetTerrain(19, 8, TerrainType.ShallowWater);

        // 440 Power of makers on thirteen Burner Generators (455) in two rows along the north edge.
        SimTestHelpers.Burners(sim, 9);
        SimTestHelpers.Burners(sim, 4, 78, 6);
        (BuildingType Type, int X, int Z, int Recipe)[] placements =
        {
            (BuildingType.Fabricator, 32, 14, 0),
            (BuildingType.Fabricator, 40, 14, 1),
            (BuildingType.Fabricator, 48, 14, 2),
            (BuildingType.Fabricator, 56, 14, 3),
            (BuildingType.Fabricator, 64, 14, 4),
            (BuildingType.ElectronicsWorks, 72, 14, 0),
            (BuildingType.ElectronicsWorks, 48, 24, 1),
            (BuildingType.Kiln, 56, 24, 2),
            (BuildingType.AssemblyPlant, 34, 34, 0),
            (BuildingType.AssemblyPlant, 46, 34, 1),
            (BuildingType.AssemblyPlant, 58, 34, 2),
            (BuildingType.Shipyard, 40, 46, 0),
            (BuildingType.Shipyard, 54, 46, 1),
            (BuildingType.WaterPump, 70, 32, 0),
            (BuildingType.Warehouse, 32, 24, 0),
            (BuildingType.Warehouse, 38, 24, 0),
            (BuildingType.Warehouse, 66, 24, 0),
            (BuildingType.Warehouse, 72, 24, 0),
            (BuildingType.Warehouse, 78, 24, 0)
        };
        foreach ((BuildingType type, int x, int z, int recipe) in placements)
        {
            // The Kiln makes Ceramic Tile at level 3 (the Tile Kiln), its recipe 2.
            Building building = sim.Debug.PlaceBuilding(type, x, z, SimTestHelpers.FirstFacing(sim, type, x, z), type == BuildingType.Kiln ? 3 : 1);
            if (building.Queues)
            {
                SimTestHelpers.Order(sim, building, recipe);
            }
        }
        // The HQ's coverage reaches every one of them.
        Assert.All(SimTestHelpers.Placed(sim).Where(b => !b.Def.IsHub), b => Assert.True(b.Online, $"{b.Type} at ({b.AnchorX}, {b.AnchorZ}) is offline"));

        double seconds = 0;
        while (!sim.CanLaunchShip() && seconds < 1200)
        {
            SimTestHelpers.Seconds(sim, 10.0);
            seconds += 10.0;
        }

        ResourceType[] parts =
        {
            ResourceType.HullPlate, ResourceType.SteelBeam, ResourceType.AluminumFrame, ResourceType.MachineParts,
            ResourceType.CompositePanel, ResourceType.CopperWire, ResourceType.Circuit, ResourceType.CeramicTile,
            ResourceType.ControlModule, ResourceType.ThrusterAssembly, ResourceType.FuelTank, ResourceType.HullSection,
            ResourceType.Engine, ResourceType.Steel, ResourceType.Aluminum
        };
        Assert.True(sim.TryLaunchShip(), $"no launch after {seconds} s: "
            + string.Join(", ", parts.Select(p => $"{p} {SimTestHelpers.Stock(sim, p)}"))
            + $"; cargo {sim.CargoUsed} / {sim.CargoPool}; power {sim.Capacity(CapacityType.Power).State}; "
            + string.Join("; ", SimTestHelpers.Placed(sim).Where(b => b.Recipe is not null).Select(b => $"{b.Type} {b.Recipe!.Name} {sim.BuildingStatusOf(b).IdleReason}")));
        Assert.Equal(1, sim.ShipsLaunched);
    }
}
