using System;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class LaterTiersTests
{
    /// <summary>
    /// The empty map (its HQ at fine x 84..93, z 2..17) with six Burner Generators on Coal (210
    /// Power), two Water Pumps on a pond at map cell (19, 6) (8 Water), and a Tank Farm for fluids.
    /// </summary>
    private static Simulation Plant(bool water = true)
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 180f);
        SimTestHelpers.Burners(sim, 6);
        sim.Debug.PlaceBuilding(BuildingType.TankFarm, 40, 0, Facing.North);
        if (water)
        {
            sim.Debug.SetTerrain(19, 6, TerrainType.ShallowWater);
            sim.Debug.PlaceBuilding(BuildingType.WaterPump, 76, 18, Facing.South);
            sim.Debug.PlaceBuilding(BuildingType.WaterPump, 70, 24, Facing.East);
        }
        return sim;
    }

    [Theory]
    [InlineData(BuildingType.Sawmill, "Lumber")]
    [InlineData(BuildingType.ConcreteMixer, "Concrete")]
    [InlineData(BuildingType.BrineWell, "Lithium")]
    [InlineData(BuildingType.SemiconductorFab, "Silicon Wafer,Processor,Solar Cell")]
    [InlineData(BuildingType.EnrichmentPlant, "Enriched Uranium,Fuel Rod")]
    [InlineData(BuildingType.ChemicalPlant, "Plastic,Rubber,Carbon Fiber,Sulfuric Acid")]
    [InlineData(BuildingType.Fabricator, "Hull Plate,Steel Beam,Aluminum Frame,Machine Parts,Composite Panel,Magnet,Electric Motor,Armor Plate")]
    [InlineData(BuildingType.ElectronicsWorks, "Copper Wire,Circuit,Insulated Cable,Battery")]
    [InlineData(BuildingType.AssemblyPlant, "Control Module,Thruster Assembly,Fuel Tank,Computer,Heat Shield,Life Support Unit,Sensor Array,Outpost Kit")]
    public void EachBuilding_RunsItsRecipes(BuildingType type, string names)
    {
        Assert.Equal(names, string.Join(",", Recipes.For(type).Select(r => r.Name)));
    }

    [Fact]
    public void EveryCatalogItem_HasASource()
    {
        var made = Enum.GetValues<BuildingType>()
            .SelectMany(type => Recipes.For(type, BuildingDefs.Levels(type)))
            .Select(r => r.Outputs[0].Type)
            .ToHashSet();
        var unmade = Enum.GetValues<ResourceType>()
            .Where(t => ResourceDefs.For(t).Kind == ResourceKind.Refined && !made.Contains(t))
            .ToList();
        Assert.Empty(unmade);
    }

    [Fact]
    public void ASiliconWaferCycle_MakesTwoWafers()
    {
        Simulation sim = Plant();
        sim.Debug.SeedStockpile(ResourceType.Silicon, 1f);
        Building fab = sim.Debug.PlaceBuilding(BuildingType.SemiconductorFab, 56, 8, Facing.North);
        SimTestHelpers.Order(sim, fab);
        Assert.True(fab.Online);

        SimTestHelpers.Seconds(sim, 10.2);

        Assert.Equal(2f, SimTestHelpers.Stock(sim, ResourceType.SiliconWafer));
    }

    [Fact]
    public void TheBrineWell_StandsOnASaltFlat_AndPumpsLithium()
    {
        Simulation sim = Plant();
        // Map cells (14..15, 2..3) are fine x 56..63, z 8..15. Desert Sand is not enough.
        (int MapX, int MapZ)[] flat =
        {
            (14, 2),
            (15, 2),
            (14, 3),
            (15, 3)
        };
        foreach ((int mapX, int mapZ) in flat)
        {
            sim.Debug.SetBiome(mapX, mapZ, BiomeType.Desert);
            sim.Debug.SetTerrain(mapX, mapZ, TerrainType.Sand);
        }
        Assert.False(sim.CanPlace(BuildingType.BrineWell, 56, 8, Facing.North));

        foreach ((int mapX, int mapZ) in flat)
        {
            sim.Debug.SetTerrain(mapX, mapZ, TerrainType.SaltFlat);
        }
        Assert.True(sim.CanPlace(BuildingType.BrineWell, 56, 8, Facing.North));
        // One column off the flat onto the grass beside it is refused.
        Assert.False(sim.CanPlace(BuildingType.BrineWell, 55, 8, Facing.North));

        // Lithium has no room at the HQ: it keeps in a Stockyard or Silo.
        Assert.True(sim.Debug.PlaceBuilding(BuildingType.Stockyard, 64, 8, Facing.North).Online);
        Building well = sim.Debug.PlaceBuilding(BuildingType.BrineWell, 56, 8, Facing.North);
        Assert.True(well.Online);
        SimTestHelpers.Seconds(sim, 20.2);

        Assert.Equal(2f, SimTestHelpers.Stock(sim, ResourceType.Lithium));
    }

    [Fact]
    public void TheCementKiln_BurnsFuel_AndNeedsNoPower()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Limestone, 6f);
        // The Cement Kiln's Cement is recipe 1.
        Building kiln = sim.Debug.PlaceBuilding(BuildingType.Kiln, 56, 8, Facing.North, 2);
        SimTestHelpers.Order(sim, kiln, 1);
        SimTestHelpers.Ticks(sim, 1);
        Assert.True(kiln.Online);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Waiting for fuel"), sim.BuildingStatusOf(kiln));

        // One Coal burns 40 s: three 12 s cycles finish.
        sim.Debug.SeedStockpile(ResourceType.Coal, 1f);
        SimTestHelpers.Seconds(sim, 37.0);

        Assert.Equal(3f, SimTestHelpers.Stock(sim, ResourceType.Cement));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Limestone));
    }

    [Fact]
    public void TheConcreteMixer_DrawsPowerAndWater_AndTakesCementAndSand()
    {
        Simulation sim = Plant();
        sim.Debug.SeedStockpile(ResourceType.Cement, 1f);
        Building mixer = sim.Debug.PlaceBuilding(BuildingType.ConcreteMixer, 56, 8, Facing.North);
        SimTestHelpers.Order(sim, mixer);
        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Waiting for Sand"), sim.BuildingStatusOf(mixer));
        Assert.Equal(5f, mixer.Def.Draw(CapacityType.Power));
        Assert.Equal(1f, mixer.Def.Draw(CapacityType.Water));

        sim.Debug.SeedStockpile(ResourceType.Sand, 2f);
        SimTestHelpers.Seconds(sim, 10.2);
        Assert.Equal(2f, SimTestHelpers.Stock(sim, ResourceType.Concrete));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Sand));
    }

    /// <summary>
    /// From seeded materials to a Computer and a Fuel Rod: two Semiconductor Fabs (wafers, then
    /// processors), an Electronics Works on Insulated Cable, an Assembly Plant on Computers, and two
    /// Enrichment Plants (Enriched Uranium, then Fuel Rods), on Burner Generators and Pumping Stations.
    /// </summary>
    [Fact]
    public void EndToEnd_SeededMaterialsReachAComputerAndAFuelRod()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        (ResourceType Type, float Amount)[] seeds =
        {
            (ResourceType.Silicon, 10f), (ResourceType.Circuit, 10f), (ResourceType.SulfuricAcid, 10f),
            (ResourceType.CopperWire, 10f), (ResourceType.Rubber, 5f), (ResourceType.UraniumOre, 10f),
            (ResourceType.Steel, 10f), (ResourceType.Coal, 500f)
        };
        foreach ((ResourceType type, float amount) in seeds)
        {
            sim.Debug.SeedStockpile(type, amount);
        }
        sim.Debug.SetTerrain(18, 8, TerrainType.ShallowWater);

        // 215 Power of makers and 20 of Pumping Stations on seven Burner Generators (245) along the
        // north edge; the four Pumping Stations' 40 Water covers the makers' 30.
        SimTestHelpers.Burners(sim, 7);
        (BuildingType Type, int X, int Z, int Recipe)[] placements =
        {
            (BuildingType.SemiconductorFab, 34, 8, 0),
            (BuildingType.SemiconductorFab, 46, 8, 1),
            (BuildingType.ElectronicsWorks, 58, 8, 2),
            (BuildingType.AssemblyPlant, 34, 20, 3),
            (BuildingType.EnrichmentPlant, 46, 20, 0),
            (BuildingType.EnrichmentPlant, 58, 20, 1),
            (BuildingType.WaterPump, 66, 32, 0),
            (BuildingType.WaterPump, 70, 26, 0),
            (BuildingType.WaterPump, 72, 36, 0),
            (BuildingType.WaterPump, 76, 30, 0),
            (BuildingType.Vault, 34, 32, 0)
        };
        foreach ((BuildingType type, int x, int z, int recipe) in placements)
        {
            int level = type == BuildingType.WaterPump ? 2 : 1;
            Building building = sim.Debug.PlaceBuilding(type, x, z, SimTestHelpers.FirstFacing(sim, type, x, z), level);
            if (building.Queues)
            {
                SimTestHelpers.Order(sim, building, recipe);
            }
        }
        // The HQ's coverage reaches every one of them.
        Assert.All(SimTestHelpers.Placed(sim).Where(b => !b.Def.IsHub), b => Assert.True(b.Online, $"{b.Type} at ({b.AnchorX}, {b.AnchorZ}) is offline"));

        double seconds = 0;
        while ((SimTestHelpers.Stock(sim, ResourceType.Computer) < 1f || SimTestHelpers.Stock(sim, ResourceType.FuelRod) < 1f) && seconds < 600)
        {
            SimTestHelpers.Seconds(sim, 10.0);
            seconds += 10.0;
        }

        ResourceType[] parts =
        {
            ResourceType.SiliconWafer, ResourceType.Processor, ResourceType.InsulatedCable, ResourceType.Computer,
            ResourceType.EnrichedUranium, ResourceType.FuelRod
        };
        string state = string.Join(", ", parts.Select(p => $"{p} {SimTestHelpers.Stock(sim, p)}"))
            + $"; power {sim.Capacity(CapacityType.Power).State}; water {sim.Capacity(CapacityType.Water).State}; "
            + string.Join("; ", SimTestHelpers.Placed(sim).Where(b => b.Recipe is not null).Select(b => $"{b.Type} {b.Recipe!.Name} {sim.BuildingStatusOf(b).IdleReason}"));
        Assert.True(SimTestHelpers.Stock(sim, ResourceType.Computer) >= 1f, $"no Computer after {seconds} s: {state}");
        Assert.True(SimTestHelpers.Stock(sim, ResourceType.FuelRod) >= 1f, $"no Fuel Rod after {seconds} s: {state}");
    }
}
