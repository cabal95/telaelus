using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;

namespace Telaelus.Sim.Tests;

public class SandTests
{
    /// <summary>
    /// The empty map with a Burner Generator on Coal (35 Power), a pond at map cell (19, 6) with two
    /// Water Pumps (8 Water), and Sand ground at map cells (5..6, 5..6) (fine x 20..27, z 20..27).
    /// </summary>
    private static Simulation Powered()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 60f);
        sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 60, 8, Facing.North);
        sim.Debug.SetTerrain(19, 6, TerrainType.ShallowWater);
        sim.Debug.PlaceBuilding(BuildingType.WaterPump, 76, 18, Facing.South);
        sim.Debug.PlaceBuilding(BuildingType.WaterPump, 70, 24, Facing.East);
        for (int mapX = 5; mapX <= 6; mapX++)
        {
            for (int mapZ = 5; mapZ <= 6; mapZ++)
            {
                sim.Debug.SetTerrain(mapX, mapZ, TerrainType.Sand);
            }
        }
        return sim;
    }

    private static void Complete(Simulation sim, ResearchProject project)
    {
        sim.Debug.SetResearchProgress(project, ResearchDefs.For(project).Work);
    }

    [Fact]
    public void Sand_IsAStoredDeposit_WithStonesLimits()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();

        Assert.Equal(ResourceKind.Deposit, ResourceDefs.For(ResourceType.Sand).Kind);
        Assert.True(ResourceDefs.For(ResourceType.Sand).HandHarvestable);
        Assert.Null(CapacityResources.CapacityOf(ResourceType.Sand));
        Assert.Equal(sim.StorageLimit(ResourceType.Stone), sim.StorageLimit(ResourceType.Sand));
        Assert.Equal(100f, sim.StorageLimit(ResourceType.Sand));
    }

    [Fact]
    public void ASandField_IsHarvestedByHand()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        // Map cell (13, 5) is fine x 52..55, z 20..23: the player stands just north of it.
        ResourceField field = sim.Debug.PlaceField(ResourceType.Sand, 13, 5, 1000f);
        SimTestHelpers.Teleport(sim, 53.5f, 19f);
        sim.Intent = new PlayerIntent
        {
            Harvest = true
        };

        // 4 s at an extractor, 3 s by hand.
        SimTestHelpers.Seconds(sim, 3.1);
        Assert.Equal(1f, SimTestHelpers.Stock(sim, ResourceType.Sand));
        Assert.Equal(999f, field.Amount);
    }

    [Fact]
    public void TheSandPit_WorksSandFields_AndNothingElse()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.PlaceField(ResourceType.Sand, 13, 5, 1000f);
        sim.Debug.PlaceField(ResourceType.IronOre, 13, 12, 1000f);
        // Centered at (47, 21), 5 from the Sand field.
        Building pit = SimTestHelpers.PlaceOnline(sim, BuildingType.SandPit, 44, 18);

        SimTestHelpers.Seconds(sim, 8.1);
        Assert.Equal(2f, SimTestHelpers.Gathered(sim, ResourceType.Sand));
        Assert.Same(SimTestHelpers.FieldAtMapCell(sim, 13, 5), SimTestHelpers.OnlyWorked(pit));

        // Beside only the Iron Ore (map cell (13, 12), fine x 52..55, z 48..51), it finds nothing.
        Building idle = SimTestHelpers.PlaceOnline(sim, BuildingType.SandPit, 44, 46);
        SimTestHelpers.Seconds(sim, 8.1);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "No fields in range"), sim.BuildingStatusOf(idle));
        Assert.Equal(0f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));
    }

    [Fact]
    public void TheGlassworks_MakesGlassFromStoredSand_AndWaitsWithout()
    {
        Simulation sim = Powered();
        Building glassworks = sim.Debug.PlaceBuilding(BuildingType.Glassworks, 44, 8, Facing.North);
        SimTestHelpers.Order(sim, glassworks);
        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Waiting for Sand"), sim.BuildingStatusOf(glassworks));

        // One Coal burns 40 s at Coal's +30%, so a 12 s cycle takes 9.2 s: four finish, the fifth waits for Sand.
        sim.Debug.SeedStockpile(ResourceType.Sand, 8f);
        SimTestHelpers.Seconds(sim, 38.0);
        Assert.Equal(4f, SimTestHelpers.Stock(sim, ResourceType.Glass));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Sand));
    }

    [Fact]
    public void TheRockCrusher_TurnsFourStoneIntoOneSandEvery30Seconds_AndStopsAtTheSandLimit()
    {
        Simulation sim = Powered();
        sim.Debug.SeedStockpile(ResourceType.Stone, 8f);
        Building crusher = sim.Debug.PlaceBuilding(BuildingType.RockCrusher, 44, 8, Facing.North);
        SimTestHelpers.Order(sim, crusher);

        SimTestHelpers.Seconds(sim, 29.5);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Sand));
        SimTestHelpers.Seconds(sim, 31);
        Assert.Equal(2f, SimTestHelpers.Stock(sim, ResourceType.Sand));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Stone));

        sim.Debug.SeedStockpile(ResourceType.Sand, sim.StorageLimit(ResourceType.Sand) - 2f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 12f);
        SimTestHelpers.Seconds(sim, 60.5);
        Assert.Equal(sim.StorageLimit(ResourceType.Sand), SimTestHelpers.Stock(sim, ResourceType.Sand));
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Storage full: Sand"), sim.BuildingStatusOf(crusher));
    }

    [Fact]
    public void BetterCrushing_MakesARockCrusherCycleTake20Seconds()
    {
        Simulation sim = Powered();
        sim.Debug.SetResearchProgress(ResearchProject.BetterCrushing, ResearchDefs.For(ResearchProject.BetterCrushing).Work);
        sim.Debug.SeedStockpile(ResourceType.Stone, 4f);
        Building crusher = sim.Debug.PlaceBuilding(BuildingType.RockCrusher, 44, 8, Facing.North);
        SimTestHelpers.Order(sim, crusher);

        SimTestHelpers.Seconds(sim, 19.5);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Sand));
        SimTestHelpers.Seconds(sim, 1);
        Assert.Equal(1f, SimTestHelpers.Stock(sim, ResourceType.Sand));
    }

    [Theory]
    [InlineData(1, 16.0)]
    [InlineData(2, 12.0)]
    [InlineData(3, 8.0)]
    public void EachSandCollectorLevel_GathersAtItsRate_OnSandGround(int level, double seconds)
    {
        Simulation sim = Powered();
        Assert.False(sim.CanPlace(BuildingType.SandCollector, 19, 20, Facing.North));
        Building collector = SimTestHelpers.PlaceOnline(sim, BuildingType.SandCollector, 20, 20, Facing.North, level);
        Assert.Equal(new[] { ResourceType.Sand }, sim.OutputChoices(collector));

        SimTestHelpers.Seconds(sim, seconds - 0.2);
        Assert.Equal(0f, SimTestHelpers.Gathered(sim, ResourceType.Sand));
        SimTestHelpers.Seconds(sim, 0.4);
        Assert.Equal(1f, SimTestHelpers.Gathered(sim, ResourceType.Sand));
    }

    [Fact]
    public void SandCollectors_GoWhollyOnSand()
    {
        Simulation sim = Powered();
        Assert.True(sim.CanPlace(BuildingType.SandCollector, 20, 20, Facing.North));
        Assert.True(sim.CanPlace(BuildingType.SandCollector, 22, 22, Facing.North));
        Assert.False(sim.CanPlace(BuildingType.SandCollector, 19, 20, Facing.North));
        Assert.False(sim.CanPlace(BuildingType.SandCollector, 22, 23, Facing.North));
    }

    [Fact]
    public void SandCollection_UnlocksTheCollector_AfterTier2()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        Assert.True(sim.IsUnlocked(BuildingType.SandPit));
        Assert.False(sim.IsUnlocked(BuildingType.SandCollector));

        Complete(sim, ResearchDefs.All.First(project => ResearchDefs.For(project).Unlocks == 2));
        Assert.False(sim.IsUnlocked(BuildingType.SandCollector));
        Assert.True(sim.IsUnlocked(BuildingType.RockCrusher));

        Complete(sim, ResearchProject.SandCollection);
        Assert.True(sim.IsUnlocked(BuildingType.SandCollector));
        Assert.False(sim.IsUnlocked(BuildingType.SandCollector, 2));
        Assert.Contains(ResearchProject.SandCollection, ResearchDefs.For(ResearchProject.SandSifting).Prerequisites);
    }

    [Fact]
    public void ASaveFromWhenSandWasCapacity_Loads_WithItsGlassworksWaitingForSand()
    {
        Simulation sim = Powered();
        Building glassworks = sim.Debug.PlaceBuilding(BuildingType.Glassworks, 44, 8, Facing.North);
        SimTestHelpers.Order(sim, glassworks);
        SaveData save = sim.Save();
        save.Capacity.Add(new CapacityData
        {
            Type = "Sand",
            Supply = 2f,
            Demand = 2f,
            Speed = 1f
        });

        Simulation loaded = Simulation.FromSave(SaveFormat.Read(SaveFormat.Write(new SaveFile
        {
            Header = new SaveHeader
            {
                SaveVersion = SaveFormat.Version
            },
            Sim = save
        })).Sim);
        SimTestHelpers.Ticks(loaded, 1);
        Building again = loaded.Buildings.Single(b => b.Type == BuildingType.Glassworks);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Waiting for Sand"), loaded.BuildingStatusOf(again));
    }
}
