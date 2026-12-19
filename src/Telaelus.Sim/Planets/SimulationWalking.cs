using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Sim.Planets;

/// <summary>
/// The player walks where they are sent (<see cref="WalkTo"/>): along the cheapest path over explored,
/// walkable cells (the trucks' search, with the player's rule), to the point itself, or when it is
/// blocked or under the fog, to the reachable cell nearest it. A walk that ends short of its target
/// because the fog was in the way looks again once more ground has been explored, so a click into the
/// fog keeps the player walking into it.
/// </summary>
public sealed partial class Simulation
{
    // ExploredCount when the current path was planned: a walk that stopped short plans again once it grows.
    private int _walkPlannedAt;

    /// <summary>
    /// Sends the player walking to a world point. Returns false (and stops any walk) when no step
    /// toward it can be taken.
    /// </summary>
    public bool WalkTo(float x, float z)
    {
        Player.Target = new Vector3(x, 0f, z);
        return PlanWalk();
    }

    /// <summary>Stops the player where they stand.</summary>
    public void StopWalking()
    {
        Player.Target = null;
        Player.Path.Clear();
        Player.Heading = Vector2.Zero;
    }

    private bool PlayerCanWalk(int x, int z)
    {
        return InBounds(x, z)
            && IsChunkGenerated(Chunk.Of(MapCellOf(x)), Chunk.Of(MapCellOf(z)))
            && IsExplored(MapCellOf(x), MapCellOf(z))
            && IsWalkable(x, z);
    }

    /// <summary>The most cells a blocked target's area may hold for a walk to head for its edge.</summary>
    private const int MaxBlockedFlood = 1024;

    // Plans the path to the target: false (and the walk stopped) when there is no step to take. A
    // target on a cell nobody can stand on (a building, a field, a rock, a pond) heads for the edge
    // of the blocked area it lies in, so the search ends there instead of running to its limit.
    private bool PlanWalk()
    {
        Vector3 target = Player.Target!.Value;
        (int gx, int gz) = CellAt(target.X, target.Z);
        PathResult result;
        bool toEdge = false;
        EnsureRegions();
        (int px, int pz) = CellAt(Player.Position.X, Player.Position.Z);
        int home = RegionAt(px, pz);
        var blocked = PlayerCanWalk(gx, gz) ? null : BlockedArea(gx, gz);
        bool reachable = home == 0 || (PlayerCanWalk(gx, gz) && RegionAt(gx, gz) == home)
            || (blocked is (HashSet<long> touched, _, _, _, _) && AreaTouchesRegion(touched, home));
        if (!reachable && NearestInRegion(home, gx, gz, px, pz) is (int nx, int nz))
        {
            // No goal cell can be reached: walk to the reachable cell nearest the target.
            toEdge = true;
            Func<int, int, bool> atNearest = (x, z) => x == nx && z == nz;
            Func<int, int, float> toNearest = (x, z) => Octile(Math.Abs(x - nx), Math.Abs(z - nz));
            result = WithLegs(FindPath(Player.Position, atNearest, toNearest, PlayerCanWalk, closest: true),
                Player.Position, PiecesNear(nx, nz), nx, nz, atNearest, toNearest, PlayerCanWalk);
        }
        else if (blocked is (HashSet<long> area, int minX, int minZ, int maxX, int maxZ))
        {
            toEdge = true;
            Func<int, int, bool> beside = (x, z) => area.Contains(PathKey(x + 1, z)) || area.Contains(PathKey(x - 1, z))
                || area.Contains(PathKey(x, z + 1)) || area.Contains(PathKey(x, z - 1));
            Func<int, int, float> toRect = (x, z) => OctileToRect(x, z, minX - 1, minZ - 1, maxX + 1, maxZ + 1);
            result = WithLegs(FindPath(Player.Position, beside, toRect, PlayerCanWalk, closest: true),
                Player.Position, PiecesWhere(minX - 1, minZ - 1, maxX + 1, maxZ + 1, beside), gx, gz, beside, toRect, PlayerCanWalk);
        }
        else
        {
            Func<int, int, bool> atTarget = (x, z) => x == gx && z == gz;
            Func<int, int, float> toTarget = (x, z) => Octile(Math.Abs(x - gx), Math.Abs(z - gz));
            result = WithLegs(FindPath(Player.Position, atTarget, toTarget, PlayerCanWalk, closest: true),
                Player.Position, PiecesNear(gx, gz), gx, gz, atTarget, toTarget, PlayerCanWalk);
        }
        _walkPlannedAt = ExploredCount;
        List<Vector3> path = result.Path!;
        if (result.Reached && !toEdge)
        {
            // End on the point itself, not its cell's center.
            if (path.Count > 0)
            {
                path[^1] = target;
            }
            else
            {
                path.Add(target);
            }
        }
        if (path.Count == 0)
        {
            StopWalking();
            return false;
        }
        Player.Path.Clear();
        Player.Path.AddRange(path);
        return true;
    }

    /// <summary>
    /// The explored cells joined by edges to a blocked cell that something stands on (a building,
    /// a field, a feature: the ground itself is walkable), with their bounds; null when the area is
    /// larger than <see cref="MaxBlockedFlood"/>, or the cell is water, lava, or under the fog (the
    /// walk then searches for the target itself and ends on the reachable cell nearest it).
    /// </summary>
    private (HashSet<long> Area, int MinX, int MinZ, int MaxX, int MaxZ)? BlockedArea(int x, int z)
    {
        bool Blocked(int cx, int cz)
        {
            return InBounds(cx, cz) && IsChunkGenerated(Chunk.Of(MapCellOf(cx)), Chunk.Of(MapCellOf(cz)))
                && IsExplored(MapCellOf(cx), MapCellOf(cz)) && !IsWalkable(cx, cz)
                && TerrainDefs.For(TerrainAt(cx, cz)).Walkable;
        }

        if (!Blocked(x, z))
        {
            return null;
        }
        var area = new HashSet<long>(CellKeyComparer.Instance) { PathKey(x, z) };
        var queue = new Queue<(int X, int Z)>();
        queue.Enqueue((x, z));
        (int minX, int minZ, int maxX, int maxZ) = (x, z, x, z);
        while (queue.Count > 0)
        {
            (int cx, int cz) = queue.Dequeue();
            foreach ((int dx, int dz) in PathSteps.AsSpan(0, 4))
            {
                int nx = cx + dx;
                int nz = cz + dz;
                if (area.Contains(PathKey(nx, nz)) || !Blocked(nx, nz))
                {
                    continue;
                }
                if (area.Count >= MaxBlockedFlood)
                {
                    return null;
                }
                area.Add(PathKey(nx, nz));
                queue.Enqueue((nx, nz));
                (minX, minZ, maxX, maxZ) = (Math.Min(minX, nx), Math.Min(minZ, nz), Math.Max(maxX, nx), Math.Max(maxZ, nz));
            }
        }
        return (area, minX, minZ, maxX, maxZ);
    }

    private bool AreaTouchesRegion(HashSet<long> area, int region)
    {
        foreach (long key in area)
        {
            int x = (int)(key >> 32);
            int z = (int)(uint)key;
            foreach ((int dx, int dz) in PathSteps.AsSpan(0, 4))
            {
                if (RegionAt(x + dx, z + dz) == region)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private void WalkPlayer(double dt)
    {
        Player.Heading = Vector2.Zero;
        if (Player.Target is null)
        {
            return;
        }
        Vector3 p = Player.Position;
        float budget = Player.Speed * TerrainSpeedAt(p.X, p.Z) * (float)dt;
        bool replanned = false;
        while (budget > 0f && Player.Path.Count > 0)
        {
            Vector3 next = Player.Path[0];
            (int nx, int nz) = CellAt(next.X, next.Z);
            if (!IsWalkable(nx, nz))
            {
                // A building was placed across the path: look again, once a tick.
                if (replanned || !PlanWalk())
                {
                    StopWalking();
                    break;
                }
                replanned = true;
                continue;
            }
            Vector3 to = next - p;
            float distance = to.Length();
            if (distance > 0f)
            {
                Player.Heading = new Vector2(to.X, to.Z) / distance;
            }
            if (distance <= budget)
            {
                p = next;
                budget -= distance;
                Player.Path.RemoveAt(0);
            }
            else
            {
                p += to / distance * budget;
                budget = 0f;
            }
        }
        Player.Position = p;

        if (Player.Target is not null && Player.Path.Count == 0)
        {
            // Stopped short (the target under the fog): go on once the walk has shown more ground.
            bool shortOfTarget = CellAt(p.X, p.Z) != CellAt(Player.Target.Value.X, Player.Target.Value.Z);
            if (!(shortOfTarget && ExploredCount != _walkPlannedAt && PlanWalk()))
            {
                Player.Target = null;
            }
        }
    }
}
