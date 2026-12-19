using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets;

namespace Telaelus.Bots.Bot;

/// <summary>A bridge span to lay: its first and last tiles' corner fine cells, and how many tiles.</summary>
public readonly record struct Span(int FromX, int FromZ, int ToX, int ToZ, int Tiles);

/// <summary>
/// Finding a bridge toward something the player cannot reach: near the player and near the
/// target, every straight span valid as the sim judges bridges that starts on ground the player
/// can walk to and lands on explored, walkable ground. The best has the least walk to its near end
/// plus straight distance from its far end to the target, preferring a far end joined to the
/// target. Spans are taken best first, and the first whose far landing is cut off wins: in another
/// walk region, or with no path to it from the near landing (the sim's own search over explored
/// ground) shorter than the straight way plus <see cref="DetourMargin"/>. (A river can always be
/// walked round at its source, so both banks share a region, but the source may be a hundred
/// cells away or unexplored.)
/// </summary>
public static class Crossing
{
    /// <summary>How far from the player or the target (fine cells, each way) a span's near end may be.</summary>
    public const int SearchRadius = 64;

    /// <summary>Map cells a walk round may add to a span before a bridge is worth laying.</summary>
    public const int DetourMargin = 30;

    /// <summary>The most spans in the player's own region checked with a path search in one look.</summary>
    public const int MaxDetourChecks = 8;

    // Added to a span whose far end is not joined to an explored, walkable target.
    private const float OtherRegionPenalty = 1000f;

    private static readonly (int X, int Z)[] Directions = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    private readonly record struct Candidate(Span Span, float Score, bool SameRegion, Vector3 Near, int LandX, int LandZ);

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

        var candidates = new List<Candidate>();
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
                        if (TileIn(sim, tx + 2 * dx, tz + 2 * dz, home)
                            || ShortestSpan(sim, tx, tz, dx, dz, home) is not (Span span, int far, int landX, int landZ))
                        {
                            continue;
                        }
                        Vector3 near = new(tx + 1, 0, tz + 1);
                        Vector3 landing = new(landX + 1, 0, landZ + 1);
                        float score = at.DistanceTo(near) + landing.DistanceTo(goal)
                            + (goalRegion != 0 && far == goalRegion ? 0f : OtherRegionPenalty);
                        candidates.Add(new Candidate(span, score, far == home, near, landX, landZ));
                    }
                }
            }
        }

        candidates.Sort((a, b) => a.Score.CompareTo(b.Score));
        int checks = 0;
        foreach (Candidate candidate in candidates)
        {
            if (!candidate.SameRegion)
            {
                return candidate.Span;
            }
            if (checks++ >= MaxDetourChecks)
            {
                break;
            }
            if (LongWayRound(sim, candidate))
            {
                return candidate.Span;
            }
        }
        return null;
    }

    /// <summary>
    /// The shortest valid span from a tile in a direction that lands on explored, walkable ground,
    /// with the landing's walk region and corner cell; null when none does.
    /// </summary>
    private static (Span Span, int Far, int LandX, int LandZ)? ShortestSpan(Simulation sim, int tx, int tz, int dx, int dz, int home)
    {
        int fx = tx + 2 * dx;
        int fz = tz + 2 * dz;
        for (int k = 1; k <= Simulation.MaxBridgeTiles; k++)
        {
            int lx = tx + 2 * dx * k;
            int lz = tz + 2 * dz * k;
            if (sim.BridgeProblem(Simulation.BridgeLine(fx, fz, lx, lz)) is not null)
            {
                continue;
            }
            int landX = lx + 2 * dx;
            int landZ = lz + 2 * dz;
            int far = sim.WalkRegionOf(landX, landZ);
            if (far == 0 || !sim.IsExplored(Simulation.MapCellOf(landX), Simulation.MapCellOf(landZ)))
            {
                return null;
            }
            return (new Span(fx, fz, lx, lz, k), far, landX, landZ);
        }
        return null;
    }

    /// <summary>
    /// Whether the walk from a span's near tile to its far landing, by the sim's path search over
    /// explored ground, is missing or longer than the straight way plus <see cref="DetourMargin"/>.
    /// </summary>
    private static bool LongWayRound(Simulation sim, Candidate candidate)
    {
        List<Vector3>? path = sim.FindPathTo(candidate.Near, candidate.LandX, candidate.LandZ);
        if (path is null)
        {
            return true;
        }
        float length = 0f;
        Vector3 from = candidate.Near;
        foreach (Vector3 point in path)
        {
            length += from.DistanceTo(point);
            from = point;
        }
        float straight = candidate.Near.DistanceTo(new Vector3(candidate.LandX + 1, 0, candidate.LandZ + 1));
        return length > straight + DetourMargin * Simulation.FineCellsPerMapCell;
    }

    /// <summary>Whether all four cells of a tile are in a walk region.</summary>
    private static bool TileIn(Simulation sim, int x, int z, int region)
    {
        return sim.WalkRegionOf(x, z) == region && sim.WalkRegionOf(x + 1, z) == region
            && sim.WalkRegionOf(x, z + 1) == region && sim.WalkRegionOf(x + 1, z + 1) == region;
    }
}
