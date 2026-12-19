using System.Linq;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class RoadTests
{
    private static Simulation EmptyMap()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        return sim;
    }

    [Fact]
    public void AStroke_IsATwoCellBand_AlongAnL_LongLegFirst_OnAnyCell()
    {
        // The brush is named by its corner cell; a straight stroke from 3 to 6 paves x 3 to 7, z 5 to 6.
        var straight = Simulation.RoadStroke(3, 5, 6, 5);
        Assert.Equal(10, straight.Count);
        Assert.Equal((3, 5), straight[0]);
        Assert.Equal((7, 6), straight.Max());
        Assert.Equal(straight.Count, straight.Distinct().Count());

        // An L along X first (the longer leg), then Z: the corner is filled, no cell twice.
        var l = Simulation.RoadStroke(1, 1, 5, 3);
        Assert.Contains((6, 1), l);
        Assert.Contains((6, 4), l);
        Assert.Contains((5, 4), l);
        Assert.DoesNotContain((1, 3), l);
        Assert.Equal(12 + 4, l.Count);
    }

    [Fact]
    public void ARoad_CostsHalfAStoneACell_ThreeQuartersOnSoftGround_RoundedPerStroke()
    {
        Assert.Equal(2f, Simulation.RoadCostWith(4, 0)[0].Amount);
        Assert.Equal(3f, Simulation.RoadCostWith(0, 4)[0].Amount);
        // One new cell rounds up to 1 Stone: the least a stroke costs.
        Assert.Equal(1f, Simulation.RoadCostWith(1, 0)[0].Amount);
        Assert.Equal(1f, Simulation.RoadCostWith(2, 0)[0].Amount);
        Assert.Equal(2f, Simulation.RoadCostWith(3, 0)[0].Amount);
        Assert.Empty(Simulation.RoadCostWith(0, 0));

        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Stone, 5f);
        // Ten grass cells: 5 Stone, laid and the stock spent.
        Assert.Equal(10, sim.TryLayRoad(3, 9, 6, 9));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Stone));
        Assert.True(sim.IsRoad(3, 9));
        Assert.True(sim.IsRoad(7, 10));
        Assert.False(sim.IsRoad(8, 10));
    }

    [Fact]
    public void AStroke_SkipsPavedCells_AndStopsWhenTheStoneRunsOut()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Stone, 2f);
        Assert.Equal(4, sim.TryLayRoad(10, 8, 10, 8));
        sim.Debug.SeedStockpile(ResourceType.Stone, 2f);

        // x 8 to 15: cells 10 and 11 are paved (free); 2 Stone pays for the first four new cells.
        RoadPlan plan = sim.PlanRoad(8, 8, 14, 8);
        Assert.Equal(4, plan.Laid);
        Assert.Equal(4, plan.Cells.Count(c => c.State == RoadCellState.Paved));
        Assert.Equal(8, plan.Cells.Count(c => c.State == RoadCellState.Short));
        Assert.Equal(6f, plan.Cost[0].Amount);
        Assert.Equal(4, sim.TryLayRoad(8, 8, 14, 8));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Stone));
        Assert.True(sim.IsRoad(9, 9));
        Assert.False(sim.IsRoad(12, 8));
    }

    [Fact]
    public void ARoad_IsRefusedOffWalkableLand()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SetTerrain(2, 2, TerrainType.ShallowWater);
        sim.Debug.SetTerrain(3, 2, TerrainType.Lava);
        sim.Debug.SetFeature(4, 2, MapFeature.Mountain);
        sim.Debug.PlaceField(ResourceType.Stone, 5, 2);
        sim.Debug.SetFeature(6, 2, MapFeature.River, Facing.South);
        sim.Debug.PlaceBuilding(BuildingType.Silo, 28, 8, Facing.North);

        Assert.False(sim.CanPaveCell((8, 8)));   // water
        Assert.False(sim.CanPaveCell((12, 8)));  // lava
        Assert.False(sim.CanPaveCell((16, 8)));  // mountain
        Assert.False(sim.CanPaveCell((20, 8)));  // field
        Assert.False(sim.CanPaveCell((25, 9)));  // river channel
        Assert.True(sim.CanPaveCell((24, 9)));   // the river's bank
        Assert.False(sim.CanPaveCell((28, 8)));  // a building
        Assert.True(sim.CanPaveCell((40, 40)));
    }

    [Fact]
    public void ABuilding_IsRefusedOverARoad()
    {
        Simulation sim = EmptyMap();
        sim.Debug.PlaceRoad(20, 20, 20, 20);
        Assert.False(sim.CanPlace(BuildingType.Silo, 19, 19, Facing.North));
        Assert.True(sim.CanPlace(BuildingType.Silo, 14, 14, Facing.North));
    }

    [Fact]
    public void AStroke_FitsAnOddTwoCellGap_FromEitherOfItsCells()
    {
        // Two Silos with a gap at x 27..28 between them, off the even grid.
        Simulation sim = EmptyMap();
        sim.Debug.PlaceBuilding(BuildingType.Silo, 21, 20, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.Silo, 29, 20, Facing.North);
        sim.Debug.SeedStockpile(ResourceType.Stone, 100f);

        // A band at x 26..27 hits the left Silo; one cell over it fits.
        Assert.Equal((27, 14, 27, 30), sim.FitRoad(26, 14, 26, 30));
        // From the gap's other cell (x 28..29 hits the right Silo) it fits the same way.
        Assert.Equal((27, 14, 27, 30), sim.FitRoad(28, 14, 28, 30));
        // A band that fits is left alone.
        Assert.Equal((27, 14, 27, 30), sim.FitRoad(27, 14, 27, 30));

        sim.TryLayRoad(26, 14, 26, 30);
        Assert.True(sim.IsRoad(27, 22));
        Assert.True(sim.IsRoad(28, 22));
        Assert.All(sim.RoadCells, c => Assert.InRange(c.X, 27, 28));
    }

    [Fact]
    public void Strokes_CrossAtAnyOffset_AndMerge()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Stone, 100f);
        sim.TryLayRoad(10, 10, 30, 10);

        // A vertical road at an odd x crosses it: the crossing is already paved, nothing is blocked.
        RoadPlan plan = sim.PlanRoad(21, 4, 21, 16);
        Assert.Equal(4, plan.Cells.Count(c => c.State == RoadCellState.Paved));
        Assert.DoesNotContain(plan.Cells, c => c.State == RoadCellState.Blocked);
        sim.TryLayRoad(21, 4, 21, 16);
        Assert.True(sim.IsRoad(21, 4));
        Assert.True(sim.IsRoad(22, 17));
    }

    [Fact]
    public void Mending_AOneCellGap_CostsOneStone()
    {
        Simulation sim = EmptyMap();
        sim.Debug.PlaceRoad(0, 20, 8, 20);
        sim.Debug.PlaceRoad(11, 20, 19, 20);
        Assert.False(sim.IsRoad(10, 20));

        sim.Debug.SeedStockpile(ResourceType.Stone, 1f);
        // One stamp over the gap: one column is paved already, so only the gap's two cells are new.
        Assert.Equal(2, sim.TryLayRoad(9, 20, 9, 20));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Stone));
        for (int x = 0; x <= 20; x++)
        {
            Assert.True(sim.IsRoad(x, 20) && sim.IsRoad(x, 21), $"cell {x} paved");
        }
    }

    [Fact]
    public void Mending_AOneCellJog_JoinsTwoOffsetRoads()
    {
        Simulation sim = EmptyMap();
        // Down x 10..11, then down x 11..12: they share column 11 where they meet.
        sim.Debug.PlaceRoad(10, 0, 10, 8);
        sim.Debug.PlaceRoad(11, 10, 11, 18);

        sim.Debug.SeedStockpile(ResourceType.Stone, 1f);
        // A stamp over the step widens it: two new cells, 1 Stone.
        Assert.Equal(2, sim.TryLayRoad(11, 8, 11, 8));
        Assert.True(sim.IsRoad(12, 8));
        Assert.True(sim.IsRoad(12, 9));
        // A truck path down the road stays on it through the jog.
        var path = sim.FindPathTo(new Vector3(10.5f, 0f, 0.5f), 12, 19)!;
        Assert.All(path, p => Assert.True(sim.IsPaved((int)p.X, (int)p.Z), $"({p.X}, {p.Z}) on the road"));
    }

    [Fact]
    public void AnOlderSave_RoadTiles_LoadAsTheirFourCells()
    {
        Simulation sim = EmptyMap();
        SaveData data = sim.Save();
        data.RoadCells.Clear();
        data.RoadTiles = new() { new[] { 20, 20 }, new[] { 22, 20 } };

        Simulation loaded = Simulation.FromSave(data);

        Assert.Equal(8, loaded.RoadCells.Count);
        Assert.True(loaded.IsRoad(23, 21));
        Assert.Null(loaded.Save().RoadTiles);
        Assert.Equal(8, loaded.Save().RoadCells.Count);
    }

    [Fact]
    public void ThePlayer_WalksAtRoadSpeed_OverMud()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SetTerrain(2, 8, TerrainType.Mud);
        sim.Debug.SetTerrain(3, 8, TerrainType.Mud);
        sim.Debug.SetTerrain(4, 8, TerrainType.Mud);
        sim.Debug.SetTerrain(5, 8, TerrainType.Mud);
        sim.Debug.PlaceRoad(8, 32, 22, 32);
        SimTestHelpers.Teleport(sim, 9.5f, 33.5f);
        sim.WalkTo(30.5f, 33.5f);

        SimTestHelpers.Seconds(sim, 1.0);

        // 6 units/s times the road's 1.5, not Mud's 0.6.
        Assert.Equal(18.5f, sim.Player.Position.X, 1);
    }

    [Fact]
    public void ATruckPath_TakesARoad_ThatSavesTime()
    {
        Simulation sim = EmptyMap();
        for (int x = 1; x <= 7; x++)
        {
            for (int z = 7; z <= 10; z++)
            {
                sim.Debug.SetTerrain(x, z, TerrainType.Mud);
            }
        }
        // Across the Mud at z 34, and a road two cells off it at z 36..37.
        sim.Debug.PlaceRoad(6, 36, 28, 36);
        var path = sim.FindPathTo(new Vector3(6.5f, 0f, 34.5f), 28, 34)!;

        int paved = path.Count(p => sim.IsPaved((int)p.X, (int)p.Z));
        Assert.True(paved > path.Count / 2, $"{paved} of {path.Count} path cells on the road");
    }

    /// <summary>A strip of ShallowWater one map cell (4 fine cells, two tiles) wide down the whole map at map column 8.</summary>
    private static Simulation Riverside()
    {
        Simulation sim = EmptyMap();
        for (int z = 0; z < sim.MapHeight; z++)
        {
            sim.Debug.SetTerrain(8, z, TerrainType.ShallowWater);
        }
        return sim;
    }

    [Fact]
    public void ABridge_OverShallowWater_LetsATruckPathCross()
    {
        Simulation sim = Riverside();
        Assert.Null(sim.FindPathTo(new Vector3(40.5f, 0f, 21f), 24, 21));

        sim.Debug.SeedStockpile(ResourceType.Wood, 24f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 8f);
        Assert.True(sim.TryLayBridge(32, 20, 34, 20));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Wood));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Stone));
        Assert.True(sim.IsWalkable(33, 21));
        Assert.Equal(Simulation.RoadSpeed, sim.CellSpeed(33, 21));

        Assert.NotNull(sim.FindPathTo(new Vector3(40.5f, 0f, 21f), 24, 21));
        Assert.False(sim.CanPlace(BuildingType.SmallHub, 33, 21, Facing.North));
    }

    [Fact]
    public void ABridge_IsRefused_WhenItDoesNotSpanOpenWaterToLand()
    {
        Simulation sim = Riverside();
        sim.Debug.SeedStockpile(ResourceType.Wood, 500f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 500f);
        Assert.Equal("A bridge runs straight", sim.BridgeProblem(Simulation.BridgeLine(32, 20, 34, 24)));
        // Along the water rather than across it: no land at its ends.
        Assert.Equal("It must land at both ends", sim.BridgeProblem(Simulation.BridgeLine(32, 20, 32, 24)));
        // Over dry land.
        Assert.Equal("Not over open water", sim.BridgeProblem(Simulation.BridgeLine(20, 20, 22, 20)));

        // Too long: a lake eight tiles wide.
        for (int x = 9; x <= 11; x++)
        {
            for (int z = 0; z < sim.MapHeight; z++)
            {
                sim.Debug.SetTerrain(x, z, TerrainType.ShallowWater);
            }
        }
        Assert.Equal("At most 12 cells long", sim.BridgeProblem(Simulation.BridgeLine(32, 20, 46, 20)));
        sim.Debug.SetTerrain(9, 5, TerrainType.DeepWater);
        Assert.Equal("Not over open water", sim.BridgeProblem(Simulation.BridgeLine(36, 20, 38, 20)));
    }

    [Fact]
    public void ABridge_CrossesAStraightRiver_OnlyAtRightAngles()
    {
        Simulation sim = EmptyMap();
        // A North-South river down map column 8, and a bend at map cell (3, 3).
        for (int z = 1; z <= 6; z++)
        {
            sim.Debug.SetFeature(8, z, MapFeature.River, Facing.South);
        }
        sim.Debug.SetFeature(3, 2, MapFeature.River, Facing.South);
        sim.Debug.SetFeature(3, 3, MapFeature.River, Facing.East);
        sim.Debug.SetFeature(4, 3, MapFeature.River, Facing.East);

        // Across the straight cell (8, 4): its channel is fine x 33..34, so two tiles from 32 to 35.
        Assert.Null(sim.BridgeProblem(Simulation.BridgeLine(32, 16, 34, 16)));
        // Along it.
        Assert.NotNull(sim.BridgeProblem(Simulation.BridgeLine(32, 14, 32, 20)));
        // Over the bend.
        Assert.NotNull(sim.BridgeProblem(Simulation.BridgeLine(12, 12, 14, 12)));
    }

    [Fact]
    public void Removing_RefundsHalf_AndABridgeWithThePlayerOnItStays()
    {
        Simulation sim = Riverside();
        sim.Debug.SeedStockpile(ResourceType.Stone, 6f);
        // Twelve cells for 6 Stone; removed, half back.
        Assert.Equal(12, sim.TryLayRoad(40, 40, 44, 40));
        Assert.Equal(12, sim.TryRemoveRoad(40, 40, 44, 40));
        Assert.Equal(3f, SimTestHelpers.Stock(sim, ResourceType.Stone));
        Assert.False(sim.IsRoad(41, 41));

        sim.Debug.PlaceBridge(32, 20, 34, 20);
        SimTestHelpers.Teleport(sim, 33f, 21f);
        Assert.Equal(0, sim.TryRemoveBridge(32, 20, 32, 20));
        SimTestHelpers.Teleport(sim, 44f, 21f);
        Assert.Equal(1, sim.TryRemoveBridge(32, 20, 32, 20));
        Assert.Equal(12f, SimTestHelpers.Stock(sim, ResourceType.Wood));
        Assert.Equal(3f + 4f, SimTestHelpers.Stock(sim, ResourceType.Stone));
        Assert.Empty(sim.Bridges);
    }
}
