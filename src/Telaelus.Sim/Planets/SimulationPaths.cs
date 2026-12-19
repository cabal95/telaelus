using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets.Buildings;

namespace Telaelus.Sim.Planets;

/// <summary>
/// Paths over fine cells for trucks and the player: A* in 8 directions without cutting corners, each
/// step costing its length over the terrain speed of the cell it enters, so a slower cell costs more.
/// A cell is passable when it is walkable, explored, and its chunk already exists (a search never
/// generates the world); for a truck the apron of its own Depot is passable too, so it can leave and
/// reach its bay (the player's walk, <see cref="Simulation.WalkTo"/>, uses the same test).
/// </summary>
public sealed partial class Simulation
{
    /// <summary>The most cells one search may expand before it gives up as unreachable.</summary>
    private const int MaxPathExpansions = 60000;

    private static readonly (int Dx, int Dz)[] PathSteps =
    {
        (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)
    };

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
        if (CertainlyUnreachable(from, RegionsBeside(ax, az, width, depth)))
        {
            return null;
        }
        Func<int, int, bool> beside = (x, z) => IsBesideRect(ax, az, width, depth, x, z);
        Func<int, int, float> toRect = (x, z) => OctileToRect(x, z, ax - 1, az - 1, ax + width, az + depth);
        Func<int, int, bool> passable = (x, z) => IsPassable(x, z, home);
        return WithLegs(FindPath(from, beside, toRect, passable), from, PiecesWhere(ax - 1, az - 1, ax + width, az + depth, beside),
            ax + width / 2, az + depth / 2, beside, toRect, passable).Path;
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
        EnsureRegions();
        if (CertainlyUnreachable(from, RegionsNear(goalX, goalZ)))
        {
            return null;
        }
        Func<int, int, bool> atGoal = (x, z) => x == goalX && z == goalZ;
        Func<int, int, float> toGoal = (x, z) => Octile(Math.Abs(x - goalX), Math.Abs(z - goalZ));
        Func<int, int, bool> passable = (x, z) => IsPassable(x, z, home);
        return WithLegs(FindPath(from, atGoal, toGoal, passable), from, PiecesNear(goalX, goalZ), goalX, goalZ, atGoal, toGoal, passable).Path;
    }

    /// <summary>
    /// A search's result: the path (the cell centers to go through, the start cell left out), or null
    /// when no goal was reached. With <c>closest</c>, an unreached goal gives the path to the cell the
    /// search found nearest it instead (empty when that is the start), and <see cref="Reached"/> is false.
    /// </summary>
    private readonly record struct PathResult(List<Vector3>? Path, bool Reached);

    // A searched cell: its passability and speed (tested once per search), and once reached, the
    // cheapest cost found to it and the cell it came from.
    private struct PathNode
    {
        public bool Passable;
        public float Speed;
        public float Cost;
        public long Came;
    }

    // Reused by every search (cleared, not reallocated); a search never runs inside another.
    private readonly Dictionary<long, PathNode> _pathNodes = new(CellKeyComparer.Instance);

    /// <summary>
    /// Hashes a packed cell key by mixing its bits: a long's own hash folds its halves together
    /// (x XOR z), which gives nearby cells the same few hashes.
    /// </summary>
    private sealed class CellKeyComparer : IEqualityComparer<long>
    {
        public static readonly CellKeyComparer Instance = new();

        public bool Equals(long a, long b)
        {
            return a == b;
        }

        public int GetHashCode(long key)
        {
            ulong mixed = (ulong)key * 0x9E3779B97F4A7C15UL;
            return (int)(mixed >> 32);
        }
    }
    private readonly PriorityQueue<(int X, int Z), float> _pathOpen = new();

    private static long PathKey(int x, int z)
    {
        return ((long)x << 32) | (uint)z;
    }

    private PathResult FindPath(Vector3 from, Func<int, int, bool> isGoal, Func<int, int, float> estimate,
        Func<int, int, bool> passable, bool closest = false)
    {
        (int sx, int sz) = CellAt(from.X, from.Z);
        if (isGoal(sx, sz) && passable(sx, sz))
        {
            return new PathResult(new List<Vector3>(), true);
        }
        Dictionary<long, PathNode> nodes = _pathNodes;
        PriorityQueue<(int X, int Z), float> open = _pathOpen;
        nodes.Clear();
        open.Clear();

        // The node for a cell, its passability and speed tested on first sight.
        ref PathNode Node(int x, int z)
        {
            ref PathNode node = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(nodes, PathKey(x, z), out bool exists);
            if (!exists)
            {
                node.Passable = passable(x, z);
                node.Speed = node.Passable ? CellSpeed(x, z) : 0f;
                node.Cost = float.PositiveInfinity;
            }
            return ref node;
        }

        long startKey = PathKey(sx, sz);
        Node(sx, sz).Cost = 0f;
        open.Enqueue((sx, sz), estimate(sx, sz));
        int expansions = 0;
        (int X, int Z) nearest = (sx, sz);
        float nearestLeft = estimate(sx, sz);
        while (open.TryDequeue(out (int X, int Z) cell, out float priority))
        {
            float here = nodes[PathKey(cell.X, cell.Z)].Cost;
            float left = estimate(cell.X, cell.Z);
            if (priority - left > here + 1e-4f)
            {
                continue;
            }
            if (isGoal(cell.X, cell.Z) && cell != (sx, sz))
            {
                return new PathResult(Rebuild(nodes, cell, startKey), true);
            }
            if (left < nearestLeft)
            {
                nearest = cell;
                nearestLeft = left;
            }
            if (++expansions > MaxPathExpansions)
            {
                break;
            }
            foreach ((int dx, int dz) in PathSteps)
            {
                int nx = cell.X + dx;
                int nz = cell.Z + dz;
                ref PathNode next = ref Node(nx, nz);
                if (!next.Passable)
                {
                    continue;
                }
                bool diagonal = dx != 0 && dz != 0;
                if (diagonal && (!Node(cell.X + dx, cell.Z).Passable || !Node(cell.X, cell.Z + dz).Passable))
                {
                    continue;
                }
                // Node() may have grown the table, so take the neighbour's node afresh.
                next = ref Node(nx, nz);
                float cost = here + (diagonal ? MathF.Sqrt(2f) : 1f) / next.Speed;
                if (next.Cost <= cost)
                {
                    continue;
                }
                next.Cost = cost;
                next.Came = PathKey(cell.X, cell.Z);
                open.Enqueue((nx, nz), cost + estimate(nx, nz));
            }
        }
        return closest ? new PathResult(Rebuild(nodes, nearest, startKey), false) : new PathResult(null, false);
    }

    private static List<Vector3> Rebuild(Dictionary<long, PathNode> nodes, (int X, int Z) goal, long start)
    {
        var cells = new List<Vector3>();
        long key = PathKey(goal.X, goal.Z);
        while (key != start)
        {
            int x = (int)(key >> 32);
            int z = (int)(uint)key;
            cells.Add(new Vector3(x + 0.5f, 0f, z + 0.5f));
            key = nodes[key].Came;
        }
        cells.Reverse();
        return cells;
    }

    /// <summary>
    /// The least the rest of a path could cost: its octile distance at the fastest speed a step can
    /// have (so A* stays exact): the road speed while any road or bridge exists, else 1, since no
    /// walkable terrain is faster.
    /// </summary>
    private float Octile(int dx, int dz)
    {
        int low = Math.Min(dx, dz);
        int high = Math.Max(dx, dz);
        float fastest = _roadCells.Count > 0 || _bridgeCells.Count > 0 ? RoadSpeed : 1f;
        return (high - low + low * MathF.Sqrt(2f)) / fastest;
    }

    private float OctileToRect(int x, int z, int minX, int minZ, int maxX, int maxZ)
    {
        int dx = x < minX ? minX - x : x > maxX ? x - maxX : 0;
        int dz = z < minZ ? minZ - z : z > maxZ ? z - maxZ : 0;
        return Octile(dx, dz);
    }
}
