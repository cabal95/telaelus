using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Sim.Tests;

/// <summary>
/// Walks whose target may be cut off: they must end where a full search would, however the
/// ground between changed since the last walk.
/// </summary>
public class WalkRegionTests
{
    // A 3x3 island of map cells at x 10..12, z 6..8 (fine x 40..51, z 24..35) inside a ring of water
    // one cell wide, open on its west side (map x 9, z 6..8) unless sealed.
    private static Simulation IslandMap(bool open)
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap(false);
        for (int x = 9; x <= 13; x++)
        {
            for (int z = 5; z <= 9; z++)
            {
                bool ring = x == 9 || x == 13 || z == 5 || z == 9;
                bool gap = x == 9 && z >= 6 && z <= 8;
                if (ring && !(open && gap))
                {
                    sim.Debug.SetTerrain(x, z, TerrainType.ShallowWater);
                }
            }
        }
        SimTestHelpers.Teleport(sim, 10.5f, 29.5f);
        return sim;
    }

    private static void WalkAndSettle(Simulation sim, float x, float z)
    {
        Assert.True(sim.WalkTo(x, z));
        SimTestHelpers.Seconds(sim, 12.0);
        Assert.False(sim.Player.Walking);
    }

    [Fact]
    public void WalkingToACutOffIsland_EndsOnTheShoreNearestTheTarget()
    {
        Simulation sim = IslandMap(open: false);

        WalkAndSettle(sim, 45.5f, 29.5f);

        // Water covers fine x 36..39 on the west; the nearest reachable cells are (35, 29) and (45, 19),
        // and the one nearer the player wins.
        Assert.Equal(35.5f, sim.Player.Position.X, 3);
        Assert.Equal(29.5f, sim.Player.Position.Z, 3);
    }

    [Fact]
    public void DrainingTheMoat_LetsTheNextWalkReachTheIsland()
    {
        Simulation sim = IslandMap(open: false);
        WalkAndSettle(sim, 45.5f, 29.5f);

        sim.Debug.SetTerrain(9, 7, TerrainType.Grass);
        WalkAndSettle(sim, 45.5f, 29.5f);

        Assert.Equal(45.5f, sim.Player.Position.X, 3);
        Assert.Equal(29.5f, sim.Player.Position.Z, 3);
    }

    [Fact]
    public void FloodingTheOnlyWayIn_CutsTheIslandOff()
    {
        Simulation sim = IslandMap(open: true);
        WalkAndSettle(sim, 45.5f, 29.5f);
        SimTestHelpers.Teleport(sim, 10.5f, 29.5f);

        for (int z = 6; z <= 8; z++)
        {
            sim.Debug.SetTerrain(9, z, TerrainType.ShallowWater);
        }
        WalkAndSettle(sim, 45.5f, 29.5f);

        Assert.Equal(35.5f, sim.Player.Position.X, 3);
        Assert.Equal(29.5f, sim.Player.Position.Z, 3);
    }

    [Fact]
    public void ABuildingSealingTheWayIn_CutsTheIslandOff_UntilItIsRemoved()
    {
        Simulation sim = IslandMap(open: true);
        WalkAndSettle(sim, 45.5f, 29.5f);
        SimTestHelpers.Teleport(sim, 10.5f, 29.5f);

        // Two Warehouses (6x6 fine cells each) over fine x 36..41, z 24..35 fill the gap.
        for (int z = 24; z <= 30; z += 6)
        {
            sim.Debug.PlaceBuilding(BuildingType.Warehouse, 36, z, Facing.North);
        }
        WalkAndSettle(sim, 45.5f, 29.5f);

        Assert.Equal(35.5f, sim.Player.Position.X, 3);
        Assert.Equal(29.5f, sim.Player.Position.Z, 3);

        for (int z = 24; z <= 30; z += 6)
        {
            sim.Debug.RemoveBuilding(36, z);
        }
        WalkAndSettle(sim, 45.5f, 29.5f);

        Assert.Equal(45.5f, sim.Player.Position.X, 3);
        Assert.Equal(29.5f, sim.Player.Position.Z, 3);
    }

    [Fact]
    public void AfterLoading_AWalkStillFindsTheWayToTheIsland()
    {
        Simulation sim = IslandMap(open: true);
        WalkAndSettle(sim, 20.5f, 50.5f);
        Simulation loaded = Simulation.FromSave(sim.Save());
        WalkAndSettle(loaded, 45.5f, 29.5f);

        Assert.Equal(45.5f, loaded.Player.Position.X, 3);
        Assert.Equal(29.5f, loaded.Player.Position.Z, 3);
    }
}
