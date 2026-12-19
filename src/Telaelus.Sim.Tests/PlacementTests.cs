using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class PlacementTests
{
    private const int X = SimTestHelpers.ClearX;
    private const int Z = SimTestHelpers.ClearZ;

    // A Shipyard facing East (20 x 12) fits at the test map's north-west corner.
    private const int ShipX = 0;
    private const int ShipZ = 0;

    [Theory]
    [InlineData(BuildingType.Mine, Facing.North, 6, 6)]
    [InlineData(BuildingType.LumberCamp, Facing.East, 6, 6)]
    [InlineData(BuildingType.Smelter, Facing.West, 8, 8)]
    [InlineData(BuildingType.Shipyard, Facing.North, 12, 20)]
    [InlineData(BuildingType.Shipyard, Facing.East, 20, 12)]
    [InlineData(BuildingType.Shipyard, Facing.South, 12, 20)]
    [InlineData(BuildingType.Shipyard, Facing.West, 20, 12)]
    public void Footprint_SwapsWidthAndDepthForEastAndWest(BuildingType type, Facing facing, int width, int depth)
    {
        Assert.Equal((width, depth), BuildingDefs.For(type).Footprint(facing));
    }

    [Fact]
    public void CanPlace_OnClearGrass()
    {
        var sim = new Simulation();
        Assert.True(sim.CanPlace(BuildingType.Warehouse, X, Z, Facing.North));
    }

    [Fact]
    public void CanPlace_RejectsWater()
    {
        var sim = new Simulation();
        Assert.False(sim.CanPlace(BuildingType.Warehouse, 36, 20, Facing.North));

        // Partially overlapping the pond's edge (fine x 36) is rejected too.
        Assert.False(sim.CanPlace(BuildingType.Warehouse, 34, 20, Facing.North));
    }

    [Fact]
    public void CanPlace_RejectsMountain()
    {
        var sim = new Simulation();
        Assert.False(sim.CanPlace(BuildingType.Silo, 16, 36, Facing.North));
    }

    [Fact]
    public void CanPlace_RejectsAnyFootprintCellOnAField()
    {
        var sim = new Simulation();
        Assert.False(sim.CanPlace(BuildingType.Silo, 40, 36, Facing.North));

        // A Warehouse at (35, 31) covers fine (40, 36), the Ore field's corner.
        Assert.False(sim.CanPlace(BuildingType.Warehouse, 35, 31, Facing.North));
    }

    [Fact]
    public void CanPlace_RejectsOccupiedCells()
    {
        var sim = new Simulation();
        sim.Debug.PlaceBuilding(BuildingType.Warehouse, X, Z, Facing.North);
        Assert.False(sim.CanPlace(BuildingType.Silo, X + 2, Z + 2, Facing.North));
        Assert.True(sim.CanPlace(BuildingType.Silo, X + 6, Z, Facing.North));
    }

    [Fact]
    public void CanPlace_RejectsOutOfBounds()
    {
        var sim = new Simulation();
        Assert.False(sim.CanPlace(BuildingType.Silo, -1, 10, Facing.North));
        Assert.False(sim.CanPlace(BuildingType.Warehouse, 59, 16, Facing.North));
        Assert.True(sim.CanPlace(BuildingType.Warehouse, 58, 16, Facing.North));
    }

    [Fact]
    public void CanPlace_ChecksTheRotatedFootprint()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();

        // Water at fine x 20..23, z 4..7. A Shipyard anchored at (8, 0) fits facing North
        // (x 8..19, z 0..19) but reaches the water facing East (x 8..27, z 0..11).
        sim.Debug.SetTerrain(5, 1, TerrainType.ShallowWater);
        Assert.True(sim.CanPlace(BuildingType.Shipyard, 8, 0, Facing.North));
        Assert.False(sim.CanPlace(BuildingType.Shipyard, 8, 0, Facing.East));
    }

    [Fact]
    public void ExtractorWithNoFieldInRange_IsPlaceable()
    {
        var sim = new Simulation();
        Assert.Empty(sim.FieldsInRange(BuildingDefs.For(BuildingType.Mine).Center(X, Z, Facing.North), 7f, ResourceType.IronOre));
        sim.Debug.PlaceBuilding(BuildingType.Mine, X, Z, Facing.North);
    }

    [Fact]
    public void TryPlaceBuilding_OccupiesEveryFootprintCell()
    {
        var sim = new Simulation();
        sim.Debug.PlaceBuilding(BuildingType.Shipyard, ShipX, ShipZ, Facing.East);

        for (int x = ShipX; x < ShipX + 20; x++)
        {
            for (int z = ShipZ; z < ShipZ + 12; z++)
            {
                Assert.False(sim.IsWalkable(x, z));
            }
        }

        Assert.True(sim.IsWalkable(ShipX + 20, ShipZ));
        Assert.True(sim.IsWalkable(ShipX, ShipZ + 12));
    }

    [Fact]
    public void Building_DerivesItsSizeAndCenterFromAnchorAndFacing()
    {
        var sim = new Simulation();
        sim.Debug.PlaceBuilding(BuildingType.Shipyard, ShipX, ShipZ, Facing.East);
        Building building = Assert.Single(SimTestHelpers.Placed(sim));

        Assert.Equal(20, building.Width);
        Assert.Equal(12, building.Depth);
        Assert.Equal(new Vector3(ShipX + 10f, 0f, ShipZ + 6f), building.Position);
    }

    [Fact]
    public void TryPlaceBuilding_FailsWithoutChangingState()
    {
        var sim = new Simulation();
        Assert.False(sim.TryPlaceBuilding(BuildingType.Warehouse, 36, 20, Facing.North));
        Assert.Empty(SimTestHelpers.Placed(sim));
    }

    // The player stands in fine cell (32, 32) of the empty map for these tests.
    [Theory]
    [InlineData(30, 30)]
    [InlineData(32, 32)]
    [InlineData(27, 27)]
    [InlineData(27, 30)]
    public void CanPlace_RejectsAFootprintContainingThePlayer(int anchorX, int anchorZ)
    {
        // A 6x6 Warehouse: around the player, and with the player on a corner or an edge.
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.TeleportPlayer(32.5f, 32.5f);
        Assert.False(sim.CanPlace(BuildingType.Warehouse, anchorX, anchorZ, Facing.North));
    }

    [Theory]
    [InlineData(33, 30)]
    [InlineData(26, 30)]
    [InlineData(30, 33)]
    [InlineData(30, 26)]
    public void CanPlace_AllowsAFootprintRightNextToThePlayer(int anchorX, int anchorZ)
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.TeleportPlayer(32.5f, 32.5f);
        Assert.True(sim.CanPlace(BuildingType.Warehouse, anchorX, anchorZ, Facing.North));
    }

    [Fact]
    public void TryPlaceBuilding_OnThePlayer_FailsWithoutChangingState()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.TeleportPlayer(32.5f, 32.5f);
        Assert.False(sim.TryPlaceBuilding(BuildingType.Warehouse, 30, 30, Facing.North));
        Assert.Empty(SimTestHelpers.Placed(sim));
        Assert.True(sim.IsWalkable(32, 32));
    }

    [Fact]
    public void PlayerOnACellBoundary_CountsAsTheCellTheirPositionFloorsTo()
    {
        // At exactly (32, 32) the player is in cell (32, 32), not (31, 31).
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.TeleportPlayer(32f, 32f);
        Assert.True(sim.CanPlace(BuildingType.Warehouse, 26, 26, Facing.North));
        Assert.False(sim.CanPlace(BuildingType.Warehouse, 32, 32, Facing.North));
    }

    [Fact]
    public void DebugPlaceBuilding_OnThePlayer_Throws()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.TeleportPlayer(32.5f, 32.5f);
        Assert.Throws<System.InvalidOperationException>(
            () => sim.Debug.PlaceBuilding(BuildingType.Silo, 32, 32, Facing.North));
    }
}
