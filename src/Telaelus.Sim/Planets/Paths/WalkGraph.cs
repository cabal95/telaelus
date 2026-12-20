using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Telaelus.Sim.Planets.Paths;

/// <summary>
/// Paths over a planet's fine cells for trucks and the player: A* in 8 directions without cutting
/// corners, each step costing its length over the speed of the cell it enters, so a slower cell
/// costs more. Walk regions (<see cref="WalkRegions"/>) say which cells a path can join at all, and
/// when a search runs out on a trip they show is reachable, the path is refined leg by leg along a
/// route over tiles (<see cref="PathTiles"/>). The graph reads the ground only through
/// <see cref="IWalkGround"/>; the planet tells it when cells change. Derived, never saved.
/// </summary>
public sealed class WalkGraph
{
    /// <summary>The most cells one search may expand before it gives up as unreachable.</summary>
    private const int MaxPathExpansions = 60000;

    /// <summary>How many route pieces one refinement leg crosses.</summary>
    private const int LegPieces = 3;

    private readonly IWalkGround _ground;
    private readonly WalkRegions _regions;
    private readonly PathTiles _tiles;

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
    private readonly Dictionary<long, PathNode> _nodes = new(Cells.Comparer);
    private readonly PriorityQueue<(int X, int Z), float> _open = new();

    public WalkGraph(IWalkGround ground)
    {
        _ground = ground;
        _regions = new WalkRegions(ground);
        _tiles = new PathTiles(ground);
    }

    /// <summary>The planet's ground changed throughout (a reset, a load, a debug edit): drop everything derived.</summary>
    public void Reset()
    {
        _tiles.Reset();
        _regions.MarkStale();
    }

    /// <summary>Cells in a fine-cell rectangle became passable (opened) or may have stopped being so.</summary>
    public void CellsChanged(int x0, int z0, int x1, int z1, bool opened)
    {
        _tiles.CellsChanged(x0, z0, x1, z1);
        _regions.CellsChanged(x0, z0, x1, z1, opened);
    }

    /// <inheritdoc cref="WalkRegions.RegionOf"/>
    public int RegionOf(int x, int z)
    {
        return _regions.RegionOf(x, z);
    }

    /// <inheritdoc cref="WalkRegions.RegionsNear"/>
    public HashSet<int> RegionsNear(int x, int z)
    {
        return _regions.RegionsNear(x, z);
    }

    /// <inheritdoc cref="WalkRegions.RegionsWhere"/>
    public HashSet<int> RegionsWhere(int x0, int z0, int x1, int z1, Func<int, int, bool> include)
    {
        return _regions.RegionsWhere(x0, z0, x1, z1, include);
    }

    /// <inheritdoc cref="WalkRegions.CertainlyUnreachable"/>
    public bool CertainlyUnreachable(Vector3 from, HashSet<int> goalRegions)
    {
        return _regions.CertainlyUnreachable(from, goalRegions);
    }

    /// <inheritdoc cref="WalkRegions.NearestInRegion"/>
    public (int X, int Z)? NearestInRegion(int region, int tx, int tz, int fromX, int fromZ)
    {
        return _regions.NearestInRegion(region, tx, tz, fromX, fromZ);
    }

    /// <summary>A goal of one fine cell.</summary>
    public PathGoal ToCell(int goalX, int goalZ)
    {
        return new PathGoal((x, z) => x == goalX && z == goalZ,
            (x, z) => Octile(Math.Abs(x - goalX), Math.Abs(z - goalZ)),
            goalX, goalZ, () => _tiles.PiecesNear(goalX, goalZ));
    }

    /// <summary>
    /// A goal of the cells in a fine-cell rectangle that pass a test, estimated by the octile
    /// distance to the rectangle; a long trip routes toward the given cell.
    /// </summary>
    public PathGoal ToRect(int minX, int minZ, int maxX, int maxZ, Func<int, int, bool> isGoal, int routeX, int routeZ)
    {
        return new PathGoal(isGoal, (x, z) => OctileToRect(x, z, minX, minZ, maxX, maxZ),
            routeX, routeZ, () => _tiles.PiecesWhere(minX, minZ, maxX, maxZ, isGoal));
    }

    /// <summary>
    /// The cheapest path from a world point to a goal over cells that pass a test. When the search
    /// runs out on a trip whose ends lie on joined pieces, the path is refined leg by leg along a
    /// route over pieces; when that fails too, the first search's result stands.
    /// </summary>
    public PathResult Find(Vector3 from, PathGoal goal, Func<int, int, bool> passable, bool closest = false)
    {
        PathResult plain = Search(from, goal.IsGoal, goal.Estimate, passable, closest);
        if (plain.Reached)
        {
            return plain;
        }
        (int sx, int sz) = Simulation.CellAt(from.X, from.Z);
        HashSet<long> goalPieces = goal.Pieces();
        HashSet<long> starts = _tiles.PiecesNear(sx, sz);
        if (starts.Count == 0 || goalPieces.Count == 0
            || _tiles.Route(starts, goalPieces, goal.RouteX + 0.5, goal.RouteZ + 0.5) is not List<long> route)
        {
            return plain;
        }
        var path = new List<Vector3>();
        Vector3 at = from;
        int k = 0;
        var neighbours = new HashSet<long>();
        while (true)
        {
            int end = Math.Min(k + LegPieces, route.Count - 1);
            var allowed = new HashSet<long>();
            for (int i = k; i <= end; i++)
            {
                allowed.Add(route[i]);
                _tiles.PieceNeighbours(route[i], neighbours);
                allowed.UnionWith(neighbours);
            }
            bool InLeg(int x, int z)
            {
                if (!passable(x, z))
                {
                    return false;
                }
                long piece = _tiles.PieceAt(x, z);
                return piece < 0 || allowed.Contains(piece);
            }
            PathResult leg;
            if (end == route.Count - 1)
            {
                leg = Search(at, goal.IsGoal, goal.Estimate, InLeg);
            }
            else
            {
                long target = route[end];
                (double cx, double cz, _) = _tiles.PieceCenter(target);
                leg = Search(at, (x, z) => _tiles.PieceAt(x, z) == target,
                    (x, z) => Octile((int)Math.Abs(x + 0.5 - cx), (int)Math.Abs(z + 0.5 - cz)), InLeg);
            }
            if (leg.Path is null)
            {
                return plain;
            }
            path.AddRange(leg.Path);
            if (leg.Path.Count > 0)
            {
                at = leg.Path[^1];
            }
            if (end == route.Count - 1)
            {
                return new PathResult(path, true);
            }
            k = end;
        }
    }

    private PathResult Search(Vector3 from, Func<int, int, bool> isGoal, Func<int, int, float> estimate,
        Func<int, int, bool> passable, bool closest = false)
    {
        (int sx, int sz) = Simulation.CellAt(from.X, from.Z);
        if (isGoal(sx, sz) && passable(sx, sz))
        {
            return new PathResult(new List<Vector3>(), true);
        }
        Dictionary<long, PathNode> nodes = _nodes;
        PriorityQueue<(int X, int Z), float> open = _open;
        nodes.Clear();
        open.Clear();

        // The node for a cell, its passability and speed tested on first sight.
        ref PathNode Node(int x, int z)
        {
            ref PathNode node = ref CollectionsMarshal.GetValueRefOrAddDefault(nodes, Cells.Key(x, z), out bool exists);
            if (!exists)
            {
                node.Passable = passable(x, z);
                node.Speed = node.Passable ? _ground.SpeedAt(x, z) : 0f;
                node.Cost = float.PositiveInfinity;
            }
            return ref node;
        }

        long startKey = Cells.Key(sx, sz);
        Node(sx, sz).Cost = 0f;
        open.Enqueue((sx, sz), estimate(sx, sz));
        int expansions = 0;
        (int X, int Z) nearest = (sx, sz);
        float nearestLeft = estimate(sx, sz);
        while (open.TryDequeue(out (int X, int Z) cell, out float priority))
        {
            float here = nodes[Cells.Key(cell.X, cell.Z)].Cost;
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
            foreach ((int dx, int dz) in Cells.Steps)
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
                next.Came = Cells.Key(cell.X, cell.Z);
                open.Enqueue((nx, nz), cost + estimate(nx, nz));
            }
        }
        return closest ? new PathResult(Rebuild(nodes, nearest, startKey), false) : new PathResult(null, false);
    }

    private static List<Vector3> Rebuild(Dictionary<long, PathNode> nodes, (int X, int Z) goal, long start)
    {
        var cells = new List<Vector3>();
        long key = Cells.Key(goal.X, goal.Z);
        while (key != start)
        {
            (int x, int z) = Cells.FromKey(key);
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
        return Cells.Octile(dx, dz) / _ground.FastestSpeed;
    }

    private float OctileToRect(int x, int z, int minX, int minZ, int maxX, int maxZ)
    {
        int dx = x < minX ? minX - x : x > maxX ? x - maxX : 0;
        int dz = z < minZ ? minZ - z : z > maxZ ? z - maxZ : 0;
        return Octile(dx, dz);
    }
}
