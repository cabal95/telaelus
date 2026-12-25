using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class ResearchTests
{
    private const ResearchProject Basic = ResearchProject.MaterialTransfer;
    private const ResearchProject Advanced = ResearchProject.AdvancedMaterialTransfer;

    /// <summary>The empty map with a Burner Generator on Coal beside the HQ, and tier 2 unlocked (Material Transfer is tier 2).</summary>
    private static Simulation Powered()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 60f);
        sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 44, 0, Facing.North);
        Complete(sim, ResearchProject.SteelWorks);
        return sim;
    }

    private static void Complete(Simulation sim, ResearchProject project)
    {
        sim.Debug.SetResearchProgress(project, ResearchDefs.For(project).Work);
    }

    private static void SeedFee(Simulation sim, ResearchProject project)
    {
        foreach (ResourceAmount cost in ResearchDefs.For(project).Fee)
        {
            sim.Debug.SeedStockpile(cost.Type, cost.Amount);
        }
    }

    [Fact]
    public void Starting_TakesTheFeeOnce_AndRefusesWithTheFeeShort()
    {
        Simulation sim = Powered();
        sim.Debug.SeedStockpile(ResourceType.Steel, 40f);
        Assert.Equal(ResearchState.Available, sim.StateOf(Basic));
        Assert.False(sim.StartResearch(Basic));

        sim.Debug.SeedStockpile(ResourceType.Copper, 20f);
        Assert.True(sim.StartResearch(Basic));
        Assert.Equal(Basic, sim.ActiveResearch);
        Assert.Equal(ResearchState.Running, sim.StateOf(Basic));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Steel));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Copper));
        Assert.True(sim.ResearchFeePaid(Basic));
    }

    [Fact]
    public void AdvancedMaterialTransfer_IsLocked_UntilMaterialTransferIsComplete()
    {
        Simulation sim = Powered();
        SeedFee(sim, Advanced);
        Assert.Equal(ResearchState.Locked, sim.StateOf(Advanced));
        Assert.False(sim.StartResearch(Advanced));

        Complete(sim, Basic);
        // Advanced Material Transfer is tier 3, so Electronics must be done too.
        Assert.Equal(ResearchState.Locked, sim.StateOf(Advanced));
        Complete(sim, ResearchProject.Electronics);

        Assert.Equal(ResearchState.Complete, sim.StateOf(Basic));
        Assert.Equal(ResearchState.Available, sim.StateOf(Advanced));
        Assert.True(sim.StartResearch(Advanced));
        Assert.False(sim.StartResearch(Basic));
    }

    [Fact]
    public void Pausing_KeepsProgressAndTheFee_AndResumingChargesNothing()
    {
        Simulation sim = Powered();
        sim.Debug.PlaceBuilding(BuildingType.ResearchLab, 52, 6, Facing.North);
        SeedFee(sim, Basic);
        Assert.True(sim.StartResearch(Basic));
        SimTestHelpers.Seconds(sim, 100.0);

        sim.PauseResearch();
        float progress = sim.ResearchProgress(Basic);
        Assert.Equal(100f, progress, 0);
        Assert.Equal(ResearchState.Paused, sim.StateOf(Basic));
        SimTestHelpers.Seconds(sim, 50.0);
        Assert.Equal(progress, sim.ResearchProgress(Basic));

        // No fee is held now, and none is needed to resume.
        Assert.True(sim.StartResearch(Basic));
        SimTestHelpers.Seconds(sim, 50.0);
        Assert.Equal(150f, sim.ResearchProgress(Basic), 0);
    }

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(1, 1f)]
    [InlineData(2, 1.5f)]
    [InlineData(3, 1.75f)]
    [InlineData(5, 2.25f)]
    public void ResearchSpeed_DiminishesWithEachLab_DownToAFloor(int labs, float speed)
    {
        Assert.Equal(speed, Simulation.SpeedOf(System.Linq.Enumerable.Repeat(1f, labs)), 4);
    }

    [Fact]
    public void OneLab_FinishesMaterialTransfer_InTwoGameDays()
    {
        Simulation sim = Powered();
        Building lab = sim.Debug.PlaceBuilding(BuildingType.ResearchLab, 52, 6, Facing.North);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "No research running"), sim.BuildingStatusOf(lab));
        SeedFee(sim, Basic);
        Assert.True(sim.StartResearch(Basic));
        Assert.Equal(new BuildingStatus(BuildingState.Working, null), sim.BuildingStatusOf(lab));
        Assert.Equal(1f, sim.ResearchSpeed);

        SimTestHelpers.Seconds(sim, 2 * Simulation.DayLength - 1.0);
        Assert.False(sim.IsResearched(Basic));
        SimTestHelpers.Seconds(sim, 1.1);

        Assert.True(sim.IsResearched(Basic));
        Assert.Null(sim.ActiveResearch);
    }

    [Fact]
    public void TwoLabs_Research_AtOneAndAHalf()
    {
        Simulation sim = Powered();
        sim.Debug.PlaceBuilding(BuildingType.ResearchLab, 52, 6, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.ResearchLab, 62, 6, Facing.North);
        SeedFee(sim, Basic);
        Assert.True(sim.StartResearch(Basic));
        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(2, sim.WorkingLabs.Count);

        SimTestHelpers.Seconds(sim, 100.0);

        Assert.Equal(1.5f, sim.ResearchSpeed);
        Assert.Equal(150f, sim.ResearchProgress(Basic), 0);
    }

    [Fact]
    public void WithNoLabWorking_ResearchWaits()
    {
        Simulation sim = Powered();
        Building lab = sim.Debug.PlaceBuilding(BuildingType.ResearchLab, 52, 6, Facing.North);
        SeedFee(sim, Basic);
        Assert.True(sim.StartResearch(Basic));
        Assert.True(sim.SetBuildingEnabled(lab.Id, false));

        SimTestHelpers.Seconds(sim, 60.0);

        Assert.Equal(0f, sim.ResearchSpeed);
        Assert.Equal(0f, sim.ResearchProgress(Basic));
        Assert.Equal(Basic, sim.ActiveResearch);
    }

    [Fact]
    public void MaterialTransfer_EmptiesEveryMinesIronOre_ThenOreGoesStraightToStorage_ButNotBauxite()
    {
        Simulation sim = Powered();
        // An online Mine on Iron Ore beside the HQ, an offline one far away, and an online Deep Mine on Bauxite.
        sim.Debug.PlaceField(ResourceType.IronOre, 12, 4, 200f);
        Building near = sim.Debug.PlaceBuilding(BuildingType.Mine, 52, 16, Facing.North);
        sim.Debug.PlaceField(ResourceType.IronOre, 2, 21, 200f);
        Building far = sim.Debug.PlaceBuilding(BuildingType.Mine, 13, 85, Facing.North);
        far.Output[ResourceType.IronOre] = 8f;
        // The Bauxite is out of the near Mine's reach, and the Iron Ore out of the Deep Mine's.
        sim.Debug.PlaceField(ResourceType.Bauxite, 5, 2, 200f);
        Building deep = sim.Debug.PlaceBuilding(BuildingType.Mine, 26, 6, Facing.North, 2);
        Assert.True(near.Online);
        Assert.False(far.Online);
        Assert.True(deep.Online);

        SimTestHelpers.Seconds(sim, 80.0);
        float buffered = near.OutputCount;
        Assert.True(buffered >= 4f);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.IronOre));

        // Completing the project moves both Mines' Iron Ore into storage at once, the offline one's too.
        sim.Debug.SetResearchProgress(Basic, ResearchDefs.For(Basic).Work);
        Assert.Equal(0f, near.OutputCount);
        Assert.Equal(0f, far.OutputCount);
        Assert.Equal(buffered + 8f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.True(sim.Transfers(ResourceType.IronOre));
        Assert.False(sim.Transfers(ResourceType.Bauxite));

        // New Iron Ore goes straight to storage; Bauxite still waits in the Deep Mine for hands or trucks.
        SimTestHelpers.Seconds(sim, 80.0);
        Assert.Equal(0f, near.OutputCount);
        Assert.True(SimTestHelpers.Stock(sim, ResourceType.IronOre) >= buffered + 8f + 4f);
        Assert.True(deep.OutputCount >= 4f);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Bauxite));

        // Bauxite keeps only in a Stockyard or Silo, not at the HQ.
        Assert.True(sim.Debug.PlaceBuilding(BuildingType.Stockyard, 52, 8, Facing.North).Online);
        float bauxite = deep.OutputCount;
        sim.Debug.SetResearchProgress(Advanced, ResearchDefs.For(Advanced).Work);
        Assert.Equal(0f, deep.OutputCount);
        Assert.Equal(bauxite, SimTestHelpers.Stock(sim, ResourceType.Bauxite));
    }

    [Fact]
    public void CompletingATransfer_EmptiesBuffersPastTheStorageLimit()
    {
        Simulation sim = Powered();
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 12, 8, Facing.North);
        mine.Output[ResourceType.IronOre] = 20f;
        mine.Output[ResourceType.TitaniumOre] = 3f;
        float limit = sim.StorageLimit(ResourceType.IronOre);
        sim.Debug.SeedStockpile(ResourceType.IronOre, limit);

        sim.Debug.SetResearchProgress(Basic, ResearchDefs.For(Basic).Work);

        Assert.Equal(limit + 20f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(3f, mine.Output[ResourceType.TitaniumOre]);
    }

    [Fact]
    public void AdvancedMaterialTransfer_LeavesTheRareResourcesToHandsAndTrucks()
    {
        Simulation sim = Powered();
        sim.Debug.SetResearchProgress(Basic, ResearchDefs.For(Basic).Work);
        sim.Debug.SetResearchProgress(Advanced, ResearchDefs.For(Advanced).Work);
        SimTestHelpers.Ticks(sim, 1);

        Assert.True(sim.Transfers(ResourceType.Bauxite));
        Assert.True(sim.Transfers(ResourceType.CrudeOil));
        foreach (ResourceType rare in new[] { ResourceType.TitaniumOre, ResourceType.RareEarths, ResourceType.UraniumOre, ResourceType.Crystals })
        {
            Assert.False(sim.Transfers(rare));
        }
    }

    [Fact]
    public void WithStorageFull_ATransferredResourceIsNotWorked_AndSpendingIsNotRefilledFromABuffer()
    {
        Simulation sim = Powered();
        sim.Debug.PlaceField(ResourceType.IronOre, 12, 4, 400f);
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 52, 16, Facing.North);
        sim.Debug.SetResearchProgress(Basic, ResearchDefs.For(Basic).Work);
        float limit = sim.StorageLimit(ResourceType.IronOre);
        sim.Debug.SeedStockpile(ResourceType.IronOre, sim.RoomFor(ResourceType.IronOre));

        SimTestHelpers.Seconds(sim, 40.0);

        Assert.Equal(limit, SimTestHelpers.Stock(sim, ResourceType.IronOre), 3);
        Assert.Equal(0f, mine.OutputCount);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Storage full: Iron Ore"), sim.BuildingStatusOf(mine));

        // Spending 10 leaves the stock down: no buffer refills it, and work on the next unit starts again.
        sim.Debug.SeedStockpile(ResourceType.IronOre, -10f);
        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(limit - 10f, SimTestHelpers.Stock(sim, ResourceType.IronOre), 3);
        Assert.Equal(new BuildingStatus(BuildingState.Working, null), sim.BuildingStatusOf(mine));
    }

    [Fact]
    public void AMineOnTitaniumOre_StillBuffersIt_AfterEveryTransfer()
    {
        Simulation sim = Powered();
        sim.Debug.SetResearchProgress(Basic, ResearchDefs.For(Basic).Work);
        sim.Debug.SetResearchProgress(Advanced, ResearchDefs.For(Advanced).Work);
        sim.Debug.PlaceField(ResourceType.TitaniumOre, 12, 4, 200f);
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 52, 16, Facing.North);
        Assert.True(sim.UsesBuffer(mine));

        SimTestHelpers.Seconds(sim, 100.0);

        Assert.True(mine.Output.TryGetValue(ResourceType.TitaniumOre, out float titanium) && titanium >= 4f);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.TitaniumOre));
    }

    [Fact]
    public void AMineWhoseFieldsAreAllTransferred_NoLongerUsesItsBuffer()
    {
        Simulation sim = Powered();
        sim.Debug.PlaceField(ResourceType.IronOre, 12, 4, 200f);
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 52, 16, Facing.North);
        SimTestHelpers.Seconds(sim, 20.0);
        Assert.True(mine.OutputCount > 0f);
        Assert.True(sim.UsesBuffer(mine));

        sim.Debug.SetResearchProgress(Basic, ResearchDefs.For(Basic).Work);

        Assert.Equal(0f, mine.OutputCount);
        Assert.False(sim.UsesBuffer(mine));
    }
}
