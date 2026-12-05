using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim;

namespace Telaelus.Bots.Bot;

/// <summary>A bridge span to lay: its first and last tiles' corner fine cells, and how many tiles.</summary>
public readonly record struct Span(int FromX, int FromZ, int ToX, int ToZ, int Tiles);

/// <summary>
/// Finding a bridge toward something the player cannot reach: near the player and near the
/// target, every straight span that starts on ground the player can walk to and lands on explored,
/// walkable ground the player cannot get to without it, valid as the sim judges bridges. Ground counts as cut off when it is
/// in another walk region, or when explored ground gives no way round to it shorter than
/// <see cref="DetourMargin"/> plus the span (a river can always be walked round at its source,
/// so both banks share a region, but the source may be a hundred cells away or unexplored). The
/// best has the least walk to its near end plus straight distance from its far end to the target,
/// preferring a far end joined to the target.
/// </summary>
public static class Crossing
{
    /// <summary>How far from the player or the target (fine cells, each way) a span's near end may be.</summary>
    public const int SearchRadius = 64;

    /// <summary>Map cells a walk round over explored ground may add to a span before a bridge is worth laying.</summary>
    public const int DetourMargin = 30;

    // How far (map cells walked) the walk round is followed; anything farther counts as cut off.
    private const int DetourLimit = 400;

    // Added to a span whose far end is not joined to an explored, walkable target.
    private const float OtherRegionPenalty = 1000f;

    private static readonly (int X, int Z)[] Directions = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    public static Span? Find(Simulation sim, (int X, int Z) targetMapCell)
    {
        Vector3 at = sim.Player.Position;
        (int px, int pz) = Simulation.CellAt(at.X, at.Z);
        int home = sim.WalkRegionOf(px, pz);
        if (home == 0)
        {
            return null;
        }
        Vector3 goal = Simulation.MapCellCenter(targetMapCell.X, targetMapCell.Z);
        (int gx, int gz) = Simulation.CellAt(goal.X, goal.Z);
        int goalRegion = sim.WalkRegionOf(gx, gz);
        Dictionary<(int X, int Z), int> walked = WalkedFrom(sim, Simulation.MapCellOf(px), Simulation.MapCellOf(pz));

        Span? best = null;
        float bestScore = float.MaxValue;
        var seen = new HashSet<(int X, int Z)>();
        foreach ((int cx, int cz) in new[] { (px, pz), (gx, gz) })
        {
            int x0 = (cx - SearchRadius) & ~1;
            int z0 = (cz - SearchRadius) & ~1;
            for (int tx = x0; tx <= cx + SearchRadius; tx += 2)
            {
                for (int tz = z0; tz <= cz + SearchRadius; tz += 2)
                {
                    if (!seen.Add((tx, tz)) || !TileIn(sim, tx, tz, home))
                    {
                        continue;
                    }
                    foreach ((int dx, int dz) in Directions)
                    {
                        if (TileIn(sim, tx + 2 * dx, tz + 2 * dz, home))
                        {
                            continue;
                        }
                        for (int k = 1; k <= Simulation.MaxBridgeTiles; k++)
                        {
                            int fx = tx + 2 * dx;
                            int fz = tz + 2 * dz;
                            int lx = tx + 2 * dx * k;
                            int lz = tz + 2 * dz * k;
                            if (sim.BridgeProblem(Simulation.BridgeLine(fx, fz, lx, lz)) is not null)
                            {
                                continue;
                            }
                            int far = sim.WalkRegionOf(lx + 2 * dx, lz + 2 * dz);
                            if (far == 0 || !sim.IsExplored(Simulation.MapCellOf(lx + 2 * dx), Simulation.MapCellOf(lz + 2 * dz))
                                || (far == home && !CutOff(walked, tx, tz, lx + 2 * dx, lz + 2 * dz)))
                            {
                                continue;
                            }
                            Vector3 near = new(tx + 1, 0, tz + 1);
                            Vector3 landing = new(lx + 2 * dx + 1, 0, lz + 2 * dz + 1);
                            float score = at.DistanceTo(near) + landing.DistanceTo(goal)
                                + (goalRegion != 0 && far == goalRegion ? 0f : OtherRegionPenalty);
                            if (score < bestScore)
                            {
                                bestScore = score;
                                best = new Span(fx, fz, lx, lz, k);
                            }
                            break;
                        }
                    }
                }
            }
        }
        return best;
    }

    /// <summary>
    /// Whether the landing tile at (toX, toZ) is cut off from the near tile at (fromX, fromZ): no walk
    /// round to it over explored ground, or one more than <see cref="DetourMargin"/> longer than
    /// the straight way.
    /// </summary>
    private static bool CutOff(Dictionary<(int X, int Z), int> walked, int fromX, int fromZ, int toX, int toZ)
    {
        (int X, int Z) near = (Simulation.MapCellOf(fromX), Simulation.MapCellOf(fromZ));
        (int X, int Z) far = (Simulation.MapCellOf(toX), Simulation.MapCellOf(toZ));
        if (!walked.TryGetValue(far, out int farSteps))
        {
            return true;
        }
        int nearSteps = walked.TryGetValue(near, out int steps) ? steps : 0;
        int straight = Math.Max(Math.Abs(far.X - near.X), Math.Abs(far.Z - near.Z));
        return farSteps - nearSteps > straight + DetourMargin;
    }

    /// <summary>Steps (8 neighbours) from a map cell to every explored, walkable map cell within <see cref="DetourLimit"/>.</summary>
    private static Dictionary<(int X, int Z), int> WalkedFrom(Simulation sim, int x0, int z0)
    {
        var steps = new Dictionary<(int X, int Z), int>
        {
            [(x0, z0)] = 0
        };
        var queue = new Queue<(int X, int Z)>();
        queue.Enqueue((x0, z0));
        while (queue.Count > 0)
        {
            (int x, int z) = queue.Dequeue();
            int next = steps[(x, z)] + 1;
            if (next > DetourLimit)
            {
                continue;
            }
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    (int X, int Z) cell = (x + dx, z + dz);
                    if ((dx != 0 || dz != 0) && !steps.ContainsKey(cell) && sim.MapInBounds(cell.X, cell.Z)
                        && sim.IsExplored(cell.X, cell.Z) && MapRoute.Walkable(sim, cell.X, cell.Z))
                    {
                        steps[cell] = next;
                        queue.Enqueue(cell);
                    }
                }
            }
        }
        return steps;
    }

    /// <summary>Whether all four cells of a tile are in a walk region.</summary>
    private static bool TileIn(Simulation sim, int x, int z, int region)
    {
        return sim.WalkRegionOf(x, z) == region && sim.WalkRegionOf(x + 1, z) == region
            && sim.WalkRegionOf(x, z + 1) == region && sim.WalkRegionOf(x + 1, z + 1) == region;
    }
}
