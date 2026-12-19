using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

/// <summary>A placed building, or an upgrade, takes time to build, and does nothing until it is built.</summary>
public class ConstructionTests
{
    // The empty map's HQ (84, 2) covers these spots (see PadTests).
    private const int DepotX = 46;
    private const int DepotZ = 14;
    private const int MineX = 50;
    private const int MineZ = 20;

    private static Simulation EmptyMap()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        return sim;
    }

    private static Simulation Stocked()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Wood, 200f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 200f);
        return sim;
    }

    [Theory]
    [InlineData(BuildingType.SmallHub, 6f)]
    [InlineData(BuildingType.Mine, 8f)]
    [InlineData(BuildingType.Smelter, 10f)]
    [InlineData(BuildingType.Shipyard, 16f)]
    public void BuildTime_GoesBySize(BuildingType type, float seconds)
    {
        Assert.Equal(seconds, BuildingDefs.For(type).BuildSeconds);
    }

    [Fact]
    public void EveryBuilding_BuildsIn6To16Seconds_ByItsLongSide()
    {
        foreach (BuildingType type in System.Enum.GetValues<BuildingType>())
        {
            BuildingDef def = BuildingDefs.For(type);
            int side = System.Math.Max(def.Width, def.Depth);
            float expected = side <= 4 ? 6f : side <= 6 ? 8f : side <= 8 ? 10f : side <= 10 ? 12f : 16f;
            Assert.Equal(expected, def.BuildSeconds);
        }
    }

    [Fact]
    public void TheCrane_IsForBuildingsWithMoreThanWoodStoneAndLumberInTheirCost()
    {
        Assert.False(BuildingDefs.For(BuildingType.Mine).UsesCrane);
        Assert.False(BuildingDefs.For(BuildingType.SmallHub).UsesCrane);
        Assert.True(BuildingDefs.For(BuildingType.Relay).UsesCrane);
        Assert.True(BuildingDefs.For(BuildingType.Shipyard).UsesCrane);
    }

    [Fact]
    public void APlacedDepot_IsUnderConstruction_ThenOnlineWithItsTruck()
    {
        Simulation sim = Stocked();
        Assert.True(sim.TryPlaceBuilding(BuildingType.Depot, DepotX, DepotZ, Facing.North));
        Building depot = sim.Buildings.Single(b => b.Type == BuildingType.Depot);

        Assert.False(depot.Built);
        Assert.Equal(depot.Def.BuildSeconds, depot.BuildLeft);
        Assert.Equal(new BuildingStatus(BuildingState.Building, "Under construction"), sim.BuildingStatusOf(depot));
        Assert.False(depot.Online);
        Assert.Empty(sim.TrucksOf(depot));

        SimTestHelpers.Seconds(sim, depot.Def.BuildSeconds / 2);
        Assert.Equal(0.5f, depot.BuildProgress, 1);
        Assert.False(depot.Built);

        SimTestHelpers.Seconds(sim, depot.Def.BuildSeconds / 2 + 0.1);
        Assert.True(depot.Built);
        Assert.Equal(0f, depot.BuildLeft);
        Assert.True(depot.Online);
        Assert.Single(sim.TrucksOf(depot));
    }

    [Fact]
    public void AMineUnderConstruction_GathersNothing()
    {
        Simulation sim = Stocked();
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, MineX, MineZ, Facing.North, built: false);
        SimTestHelpers.Seconds(sim, 4.0);
        Assert.Equal(0f, mine.OutputCount);
        Assert.Null(SimTestHelpers.OnlyWorked(mine));
        Assert.False(mine.Online);
    }

    [Fact]
    public void AStockyardUnderConstruction_RaisesNoStorageLimit()
    {
        Simulation sim = EmptyMap();
        float before = sim.StorageLimit(ResourceType.Wood);
        Building stockyard = sim.Debug.PlaceBuilding(BuildingType.Stockyard, DepotX, DepotZ, Facing.North, built: false);
        SimTestHelpers.Connect(sim, stockyard.Position.X, stockyard.Position.Z);
        Assert.False(stockyard.Online);
        Assert.Equal(before, sim.StorageLimit(ResourceType.Wood));

        SimTestHelpers.Seconds(sim, stockyard.Def.BuildSeconds + 0.1);
        Assert.True(stockyard.Online);
        Assert.True(sim.StorageLimit(ResourceType.Wood) > before);
    }

    [Fact]
    public void AHubUnderConstruction_LinksNothing_UntilBuilt()
    {
        Simulation sim = EmptyMap();
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 20, 60, Facing.North);
        Assert.False(mine.Online);
        int before = sim.Buildings.Count;
        SimTestHelpers.Connect(sim, mine.Position.X, mine.Position.Z);
        Assert.True(mine.Online);

        // Rebuild the last hub of the chain from scratch.
        Building hub = sim.Buildings.Skip(before).Last();
        sim.Debug.RemoveBuilding(hub.AnchorX, hub.AnchorZ);
        Building rebuilt = sim.Debug.PlaceBuilding(hub.Type, hub.AnchorX, hub.AnchorZ, hub.Facing, built: false);
        Assert.False(rebuilt.Online);
        Assert.False(mine.Online);

        SimTestHelpers.Seconds(sim, rebuilt.Def.BuildSeconds + 0.1);
        Assert.True(rebuilt.Online);
        Assert.True(mine.Online);
    }

    [Fact]
    public void AnOfflineBuilding_StillBuilds()
    {
        Simulation sim = EmptyMap();
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 20, 60, Facing.North, built: false);
        SimTestHelpers.Seconds(sim, mine.Def.BuildSeconds + 0.1);
        Assert.True(mine.Built);
        Assert.False(mine.Online);
    }

    [Fact]
    public void NoSettingChanges_WhileItBuilds()
    {
        Simulation sim = Stocked();
        sim.Debug.SeedStockpile(ResourceType.Iron, 50f);
        Building depot = sim.Debug.PlaceBuilding(BuildingType.Depot, DepotX, DepotZ, Facing.North, built: false);
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, MineX, MineZ + 10, Facing.North, built: false);

        Assert.False(sim.SetBuildingEnabled(smelter.Id, false));
        Assert.True(smelter.Enabled);
        Assert.False(sim.QueueCraft(smelter.Id, 0, 5));
        Assert.False(sim.SetFuelChoice(smelter.Id, ResourceType.Wood));
        Assert.False(sim.CanBuyTruck(depot));
        Assert.False(sim.TryBuyTruck(depot.Id));

        SimTestHelpers.Seconds(sim, smelter.Def.BuildSeconds + 0.1);
        Assert.True(sim.QueueCraft(smelter.Id, 0, 5));
        Assert.True(sim.SetBuildingEnabled(smelter.Id, false));
    }

    [Fact]
    public void Cancel_RefundsTheWholeCost_AndRemovesIt()
    {
        Simulation sim = Stocked();
        Assert.True(sim.TryPlaceBuilding(BuildingType.Mine, MineX, MineZ, Facing.North));
        Building mine = sim.Buildings.Single(b => b.Type == BuildingType.Mine);
        Assert.Equal(175f, SimTestHelpers.Stock(sim, ResourceType.Wood));
        Assert.False(sim.TryDestroyBuilding(mine.Id));

        SimTestHelpers.Seconds(sim, 3.0);
        Assert.True(sim.TryCancelConstruction(mine.Id));

        Assert.DoesNotContain(mine, sim.Buildings);
        Assert.Null(sim.BuildingAt(MineX, MineZ));
        Assert.Equal(200f, SimTestHelpers.Stock(sim, ResourceType.Wood));
        Assert.Equal(200f, SimTestHelpers.Stock(sim, ResourceType.Stone));
    }

    [Fact]
    public void Cancel_RefusesABuiltBuilding()
    {
        Simulation sim = Stocked();
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, MineX, MineZ, Facing.North);
        Assert.False(sim.TryCancelConstruction(mine.Id));
        Assert.Contains(mine, sim.Buildings);
    }

    private static (Simulation Sim, Building Smelter) SmelterReadyToUpgrade()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SetResearchProgress(ResearchDefs.All.First(p => ResearchDefs.For(p).Unlocks == 2), 1e9f);
        sim.Debug.SetResearchProgress(ResearchProject.Steelmaking, 1e9f);
        Building smelter = SimTestHelpers.PlaceOnline(sim, BuildingType.Smelter, SimTestHelpers.ClearX, SimTestHelpers.ClearZ);
        foreach (ResourceAmount cost in sim.UpgradePrice(smelter))
        {
            sim.Debug.SeedStockpile(cost.Type, cost.Amount);
        }
        return (sim, smelter);
    }

    [Fact]
    public void AnUpgrade_StopsTheBuilding_ForTheNewLevelsBuildTime()
    {
        (Simulation sim, Building smelter) = SmelterReadyToUpgrade();
        Assert.True(sim.TryUpgrade(smelter.Id));

        Assert.Equal(2, smelter.Level);
        Assert.False(smelter.Built);
        Assert.Equal(1, smelter.UpgradingFrom);
        Assert.Equal(BuildingState.Building, sim.BuildingStatusOf(smelter).State);
        Assert.False(smelter.Online);
        Assert.False(sim.CanUpgrade(smelter));

        SimTestHelpers.Seconds(sim, smelter.Def.BuildSeconds + 0.1);
        Assert.True(smelter.Built);
        Assert.Equal(0, smelter.UpgradingFrom);
        Assert.True(smelter.Online);
        Assert.Equal(2, smelter.Level);
    }

    [Fact]
    public void CancellingAnUpgrade_RefundsItsPrice_AndRestoresThePreviousLevel()
    {
        (Simulation sim, Building smelter) = SmelterReadyToUpgrade();
        var price = sim.UpgradePrice(smelter).ToList();
        int paid = smelter.Paid.Count;
        Assert.True(sim.TryUpgrade(smelter.Id));
        Assert.All(price, cost => Assert.Equal(0f, SimTestHelpers.Stock(sim, cost.Type)));

        SimTestHelpers.Seconds(sim, 2.0);
        Assert.True(sim.TryCancelConstruction(smelter.Id));

        Assert.Equal(1, smelter.Level);
        Assert.Equal("Smelter", smelter.Def.Name);
        Assert.True(smelter.Built);
        Assert.True(smelter.Online);
        Assert.Equal(paid, smelter.Paid.Count);
        Assert.All(price, cost => Assert.Equal(cost.Amount, SimTestHelpers.Stock(sim, cost.Type)));
    }

    [Fact]
    public void AForester_PlantsItsPlot_WhenBuilt()
    {
        Simulation sim = EmptyMap();
        Building forester = sim.Debug.PlaceBuilding(BuildingType.Forester, 47, 11, Facing.North, built: false);
        SimTestHelpers.Ticks(sim, 1);
        Assert.Null(forester.Plot);

        SimTestHelpers.Seconds(sim, forester.Def.BuildSeconds + 0.1);
        Assert.NotNull(forester.Plot);
    }

    [Fact]
    public void Construction_SurvivesASave()
    {
        (Simulation sim, Building smelter) = SmelterReadyToUpgrade();
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, MineX, MineZ, Facing.North, built: false);
        Assert.True(sim.TryUpgrade(smelter.Id));
        SimTestHelpers.Seconds(sim, 2.0);

        Simulation loaded = Simulation.FromSave(sim.Save());
        Building loadedMine = loaded.BuildingById(mine.Id)!;
        Building loadedSmelter = loaded.BuildingById(smelter.Id)!;
        Assert.Equal(mine.BuildLeft, loadedMine.BuildLeft, 3);
        Assert.False(loadedMine.Online);
        Assert.Equal(1, loadedSmelter.UpgradingFrom);
        Assert.Equal(smelter.BuildLeft, loadedSmelter.BuildLeft, 3);

        Assert.True(loaded.TryCancelConstruction(loadedSmelter.Id));
        Assert.Equal(1, loadedSmelter.Level);
    }
}
