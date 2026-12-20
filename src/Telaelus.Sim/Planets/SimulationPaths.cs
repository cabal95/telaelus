using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Paths;

namespace Telaelus.Sim.Planets;

/// <summary>
/// Paths for trucks and the player, searched by the planet's <see cref="WalkGraph"/>. A cell is
/// passable when it is walkable, explored, and its chunk already exists (a search never generates
/// the world); for a truck the apron of its own Depot is passable too, so it can leave and reach its
/// bay (the player's walk, <see cref="Simulation.WalkTo"/>, uses the same test).
/// </summary>
public sealed partial class Simulation
{
    private bool IsPassable(int x, int z, Building? home)
    {
        if (home is not null && InFootprint(home, x, z))
        {
            // A truck's own Depot: only the apron its bays stand on, never the shed behind.
            return OnApron(home, x, z);
        }
        return PlayerCanWalk(x, z);
    }

    /// <summary>Whether a cell of a Depot lies in its front half, the apron its trucks park on.</summary>
    private static bool OnApron(Building depot, int x, int z)
    {
        Vector3 center = new(x + 0.5f, 0f, z + 0.5f);
        return (center - depot.Position).Dot(FrontOf(depot)) > 0f;
    }

    private static bool InFootprint(Building building, int x, int z)
    {
        return x >= building.AnchorX && x < building.AnchorX + building.Width
            && z >= building.AnchorZ && z < building.AnchorZ + building.Depth;
    }

    /// <summary>Whether a cell is a goal: beside the building's footprint by an edge, or inside it when it is the truck's own Depot.</summary>
    private static bool IsBeside(Building building, int x, int z)
    {
        bool alongX = x >= building.AnchorX && x < building.AnchorX + building.Width;
        bool alongZ = z >= building.AnchorZ && z < building.AnchorZ + building.Depth;
        return (alongX && (z == building.AnchorZ - 1 || z == building.AnchorZ + building.Depth))
            || (alongZ && (x == building.AnchorX - 1 || x == building.AnchorX + building.Width));
    }

    /// <summary>
    /// The cheapest path from a world point to a passable cell beside a building's footprint, as
    /// the cell centers to drive through (the start cell left out), or null when none is reachable.
    /// </summary>
    public List<Vector3>? FindPathBeside(Vector3 from, Building building, Building? home = null)
    {
        (int ax, int az, int width, int depth) = ReachOf(building);
        Func<int, int, bool> beside = (x, z) => IsBesideRect(ax, az, width, depth, x, z);
        if (_walk.CertainlyUnreachable(from, _walk.RegionsWhere(ax - 1, az - 1, ax + width, az + depth, beside)))
        {
            return null;
        }
        PathGoal goal = _walk.ToRect(ax - 1, az - 1, ax + width, az + depth, beside, ax + width / 2, az + depth / 2);
        return _walk.Find(from, goal, (x, z) => IsPassable(x, z, home)).Path;
    }

    private static bool IsBesideRect(int ax, int az, int width, int depth, int x, int z)
    {
        bool alongX = x >= ax && x < ax + width;
        bool alongZ = z >= az && z < az + depth;
        return (alongX && (z == az - 1 || z == az + depth)) || (alongZ && (x == ax - 1 || x == ax + width));
    }

    /// <summary>The cheapest path from a world point to one fine cell, or null when it cannot be reached.</summary>
    public List<Vector3>? FindPathTo(Vector3 from, int goalX, int goalZ, Building? home = null)
    {
        if (_walk.CertainlyUnreachable(from, _walk.RegionsNear(goalX, goalZ)))
        {
            return null;
        }
        return _walk.Find(from, _walk.ToCell(goalX, goalZ), (x, z) => IsPassable(x, z, home)).Path;
    }

    /// <summary>
    /// The walk region of a fine cell: two cells with the same nonzero region are joined by
    /// explored ground the player can walk; 0 when the player cannot walk the cell. A region's
    /// number can change when regions join, so compare numbers read at the same time.
    /// </summary>
    public int WalkRegionOf(int x, int z)
    {
        return _walk.RegionOf(x, z);
    }
}
