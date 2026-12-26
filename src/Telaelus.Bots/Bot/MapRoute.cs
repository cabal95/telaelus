using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets;

namespace Telaelus.Bots.Bot;

/// <summary>
/// A way around what a straight line cannot cross (a lake, a lava field): the shortest run of
/// explored, passable map cells from a target back to a cell that counts as reached, searched
/// breadth-first over 8 neighbours (so it never visits more cells than are explored). A hub chain
/// passes over buildable cells; the player's walk over walkable ones, never between two that touch
/// only at a blocked corner.
/// </summary>
public static class MapRoute
{
    /// <summary>How far along a route over explored ground a leg walks, in map cells: well within one path search.</summary>
    public const int WaypointLead = 40;

    /// <summary>
    /// The cells from the reached one to the target's, or null when explored ground joins none. A
    /// <paramref name="walked"/> route passes no blocked corner, but for the step to the target, which
    /// the player stops short of.
    /// </summary>
    public static List<(int X, int Z)>? Find(Simulation sim, (int X, int Z) target, Func<int, int, bool> reached,
        Func<Simulation, int, int, bool> passable, bool walked = false)
    {
        var from = new Dictionary<(int X, int Z), (int X, int Z)>
        {
            [target] = target
        };
        var queue = new Queue<(int X, int Z)>();
        queue.Enqueue(target);
        while (queue.Count > 0)
        {
            (int x, int z) = queue.Dequeue();
            if (reached(x, z))
            {
                var path = new List<(int X, int Z)>();
                for ((int X, int Z) cell = (x, z); cell != target; cell = from[cell])
                {
                    path.Add(cell);
                }
                path.Add(target);
                return path;
            }
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    (int X, int Z) next = (x + dx, z + dz);
                    if ((dx != 0 || dz != 0) && !from.ContainsKey(next) && sim.MapInBounds(next.X, next.Z)
                        && sim.IsExplored(next.X, next.Z) && passable(sim, next.X, next.Z)
                        && (!walked || (x, z) == target || Joined(sim, (x, z), next)))
                    {
                        from[next] = (x, z);
                        queue.Enqueue(next);
                    }
                }
            }
        }
        return null;
    }

    /// <summary>The walkable route from beside the player to a target cell, or null when explored ground joins none.</summary>
    public static List<(int X, int Z)>? FromPlayer(Simulation sim, (int X, int Z) target)
    {
        Vector3 at = sim.Player.Position;
        int atX = Simulation.MapCellOf((int)MathF.Floor(at.X));
        int atZ = Simulation.MapCellOf((int)MathF.Floor(at.Z));
        return Find(sim, target, (x, z) => Math.Abs(x - atX) <= 1 && Math.Abs(z - atZ) <= 1 && Joined(sim, (atX, atZ), (x, z)),
            Walkable, walked: true);
    }

    /// <summary>Whether the player can step between two neighbouring cells: across an edge, or past a corner with a walkable cell beside it.</summary>
    private static bool Joined(Simulation sim, (int X, int Z) a, (int X, int Z) b)
    {
        return a.X == b.X || a.Z == b.Z || Walkable(sim, a.X, b.Z) || Walkable(sim, b.X, a.Z);
    }

    /// <summary>The cell a walk along a route heads for next: a lead's length on, else the one beside the target.</summary>
    public static (int X, int Z) Waypoint(List<(int X, int Z)>? route, (int X, int Z) target)
    {
        return route switch
        {
            { Count: > WaypointLead } => route[WaypointLead],
            { Count: > 1 } => route[^2],
            _ => target
        };
    }

    /// <summary>Whether a hub could stand on a map cell (tested at its center).</summary>
    public static bool Buildable(Simulation sim, int x, int z)
    {
        int fine = Simulation.FineCellsPerMapCell;
        return sim.IsBuildable(x * fine + fine / 2, z * fine + fine / 2);
    }

    /// <summary>Whether the player can walk a map cell (tested at its center: terrain, features, fields, and buildings).</summary>
    public static bool Walkable(Simulation sim, int x, int z)
    {
        int fine = Simulation.FineCellsPerMapCell;
        return sim.IsWalkable(x * fine + fine / 2, z * fine + fine / 2);
    }
}
