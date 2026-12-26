using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Bots.Tests;

/// <summary>
/// Routes over the empty map (24 map cells square, all explored) with deep water on its diagonal,
/// the cells (n, n), so (n + 1, n) and (n, n + 1) touch only at a corner between two water cells.
/// </summary>
public class MapRouteTests
{
    private static readonly (int X, int Z) Target = (4, 14);

    private static Simulation Diagonal(params int[] open)
    {
        var sim = new Simulation(WorldSettings.Empty);
        for (int n = 0; n < sim.MapWidth; n++)
        {
            if (!open.Contains(n))
            {
                sim.Debug.SetTerrain(n, n, TerrainType.DeepWater);
            }
        }
        return sim;
    }

    private static List<(int X, int Z)>? RouteFrom(Simulation sim, int x, int z)
    {
        Godot.Vector3 at = Simulation.MapCellCenter(x, z);
        sim.Debug.TeleportPlayer(at.X, at.Z);
        return MapRoute.FromPlayer(sim, Target);
    }

    [Fact]
    public void AWalk_CrossesDiagonalWater_AtItsGap()
    {
        List<(int X, int Z)>? route = RouteFrom(Diagonal(open: 18), 12, 6);

        Assert.NotNull(route);
        Assert.True(route.Max(cell => cell.X) >= 18, "crossed before the gap at (18, 18)");
    }

    [Theory]
    [InlineData(12, 6)]
    [InlineData(10, 9)]
    public void AWalk_HasNoRoute_OverUnbrokenDiagonalWater(int x, int z)
    {
        Assert.Null(RouteFrom(Diagonal(), x, z));
    }

    [Fact]
    public void AWalk_StepsDiagonally_PastACornerWithOneOpenSide()
    {
        Simulation sim = Diagonal(open: 10);

        List<(int X, int Z)>? route = MapRoute.Find(sim, (9, 10), (x, z) => (x, z) == (10, 9), MapRoute.Walkable, walked: true);

        // From (10, 9) to (9, 10): (9, 9) is water and (10, 10) is open.
        Assert.Equal(new[] { (10, 9), (9, 10) }, route);
    }

    [Fact]
    public void AWalk_ReachesATargetSeenPastAClosedCorner_FromTheCellDiagonalToIt()
    {
        Simulation sim = Diagonal();
        Godot.Vector3 at = Simulation.MapCellCenter(14, 9);
        sim.Debug.TeleportPlayer(at.X, at.Z);

        List<(int X, int Z)>? route = MapRoute.FromPlayer(sim, (9, 10));

        Assert.NotNull(route);
        Assert.Equal((10, 9), route[^2]);
    }

    [Fact]
    public void ARouteOverBuildableCells_PassesTheCorner()
    {
        List<(int X, int Z)>? route = MapRoute.Find(Diagonal(), Target, (x, z) => (x, z) == (12, 6), MapRoute.Buildable);

        Assert.NotNull(route);
    }
}
