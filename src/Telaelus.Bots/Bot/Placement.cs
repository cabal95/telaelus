using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Bots.Bot;

/// <summary>A building spot: an anchor fine cell and a facing.</summary>
public readonly record struct Spot(int X, int Z, Facing Facing);

/// <summary>
/// The placement search. Candidate anchors are searched outward from a center, nearest first; a
/// candidate must pass the sim's <c>CanPlace</c>, be online when asked (<c>WouldBeOnline</c>), meet
/// the caller's test, and leave a clear ring one fine cell wide around its footprint (no building
/// or field on the ring). Among the candidates within 10% of the nearest one, the Ties stream picks.
/// Spots off Sand come first: Sand is kept for the buildings that need it while anywhere else fits.
/// </summary>
/// <remarks>
/// The candidates are grouped in rings one fine cell wide by distance, and a ring is sorted only
/// when the search reaches it, so a search that finds its spot near the center never sorts the
/// rest. Each candidate is tested once for both rules (off Sand, and anywhere).
/// </remarks>
public static class Placement
{
    private const int MaxTies = 8;

    private static readonly Facing[] Facings =
    {
        Facing.South,
        Facing.East
    };

    /// <summary>A building that must face water tries every facing: its front decides where it fits.</summary>
    private static readonly Facing[] AllFacings =
    {
        Facing.South,
        Facing.East,
        Facing.North,
        Facing.West
    };

    private static readonly IComparer<(float Distance, Spot Spot)> Nearest = Comparer<(float Distance, Spot Spot)>.Create((a, b) =>
    {
        int byDistance = a.Distance.CompareTo(b.Distance);
        if (byDistance != 0)
        {
            return byDistance;
        }
        return (a.Spot.X, a.Spot.Z, a.Spot.Facing).CompareTo((b.Spot.X, b.Spot.Z, b.Spot.Facing));
    });

    // Reused by each thread's searches (a batch runs a bot per thread), grown as needed.
    [ThreadStatic]
    private static (float Distance, Spot Spot)[]? _gathered;

    [ThreadStatic]
    private static (float Distance, Spot Spot)[]? _ordered;

    [ThreadStatic]
    private static int[]? _rings;

    /// <summary>
    /// A spot for a building within <paramref name="radius"/> of a center, or null. Candidates no
    /// farther than <paramref name="minDistance"/> are skipped: a caller widening its search passes
    /// the radius it already searched without finding a spot, online or off. With a log, the search
    /// is counted under the building, the purpose, and its outcome.
    /// </summary>
    public static Spot? Find(Simulation sim, BotRandom random, BuildingType type, Vector3 center, float radius,
        bool requireOnline, Func<Spot, Vector3, bool>? accept = null, float minDistance = 0f, SearchLog? log = null,
        string? purpose = null)
    {
        long started = log is null ? 0 : Stopwatch.GetTimestamp();
        Spot? spot = Search(sim, random, type, center, radius, minDistance, requireOnline, accept);
        if (log is not null)
        {
            string outcome = spot is null ? "none" : requireOnline ? "found online" : "found offline";
            log.Add(BuildingDefs.For(type).Name, purpose ?? "", outcome, Stopwatch.GetElapsedTime(started).TotalSeconds);
        }
        return spot;
    }

    private static bool OnSand(Simulation sim, BuildingDef def, Spot spot)
    {
        (int width, int depth) = def.Footprint(spot.Facing);
        for (int x = spot.X; x < spot.X + width; x++)
        {
            for (int z = spot.Z; z < spot.Z + depth; z++)
            {
                if (sim.TerrainAt(x, z) == TerrainType.Sand)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>The spots found within 10% of the nearest, up to <see cref="MaxTies"/>.</summary>
    private struct Ties
    {
        public Ties()
        {
        }

        public float First = -1f;
        public int Count;
        public Spot[] Spots = new Spot[MaxTies];

        /// <summary>Whether a candidate this far can no longer join (the window or the list is full).</summary>
        public readonly bool Closed(float distance)
        {
            return Count >= MaxTies || (First >= 0f && distance > First * 1.1f + 0.5f);
        }

        public void Add(float distance, Spot spot)
        {
            if (First < 0f)
            {
                First = distance;
            }
            Spots[Count++] = spot;
        }
    }

    private static Spot? Search(Simulation sim, BotRandom random, BuildingType type, Vector3 center, float radius,
        float minDistance, bool requireOnline, Func<Spot, Vector3, bool>? accept)
    {
        BuildingDef def = BuildingDefs.For(type);
        bool keepSand = def.Placement != Telaelus.Sim.Planets.Buildings.Placement.OnSand;
        int ringCount = Gather(def, center, radius, minDistance);
        (float Distance, Spot Spot)[] ordered = _ordered!;
        int[] rings = _rings!;

        var clear = new Ties();
        var any = new Ties();
        bool anyClosed = false;
        for (int ring = 0; ring < ringCount; ring++)
        {
            int from = rings[ring];
            int length = rings[ring + 1] - from;
            if (length == 0)
            {
                continue;
            }
            Array.Sort(ordered, from, length, Nearest);
            for (int i = from; i < from + length; i++)
            {
                (float distance, Spot spot) = ordered[i];
                // Off Sand wins once it has a spot, so anywhere stops counting then.
                if (keepSand && clear.Closed(distance))
                {
                    return clear.Spots[random.Pick(BotStream.Ties, clear.Count)];
                }
                anyClosed = anyClosed || any.Closed(distance);
                bool wantAny = !anyClosed && clear.Count == 0;
                if (!keepSand && anyClosed)
                {
                    return any.Spots[random.Pick(BotStream.Ties, any.Count)];
                }
                bool wantClear = keepSand && !OnSand(sim, def, spot);
                if ((!wantClear && !wantAny) || !Fits(sim, type, spot, requireOnline, accept))
                {
                    continue;
                }
                if (wantClear)
                {
                    clear.Add(distance, spot);
                }
                if (wantAny)
                {
                    any.Add(distance, spot);
                }
            }
        }
        if (keepSand && clear.Count > 0)
        {
            return clear.Spots[random.Pick(BotStream.Ties, clear.Count)];
        }
        return any.Count > 0 ? any.Spots[random.Pick(BotStream.Ties, any.Count)] : null;
    }

    /// <summary>
    /// Every candidate past the minimum and within the radius, grouped into rings one fine cell wide
    /// by distance (unsorted within a ring) in the thread's buffers; returns the ring count.
    /// </summary>
    private static int Gather(BuildingDef def, Vector3 center, float radius, float minDistance)
    {
        int reach = (int)MathF.Ceiling(radius) + Math.Max(def.Width, def.Depth);
        int cx = (int)MathF.Floor(center.X);
        int cz = (int)MathF.Floor(center.Z);
        Facing[] facings = def.Placement is Telaelus.Sim.Planets.Buildings.Placement.FacingWater or Telaelus.Sim.Planets.Buildings.Placement.FacingRiver ? AllFacings : Facings;
        int most = facings.Length * (2 * reach + 1) * (2 * reach + 1);
        if (_gathered is null || _gathered.Length < most)
        {
            _gathered = new (float, Spot)[most];
            _ordered = new (float, Spot)[most];
        }
        int ringCount = (int)radius + 1;
        if (_rings is null || _rings.Length < ringCount + 1)
        {
            _rings = new int[ringCount + 1];
        }
        (float Distance, Spot Spot)[] gathered = _gathered;
        int[] rings = _rings;
        Array.Clear(rings, 0, ringCount + 1);

        int count = 0;
        foreach (Facing facing in facings)
        {
            (int width, int depth) = def.Footprint(facing);
            for (int x = cx - reach; x <= cx + reach; x++)
            {
                for (int z = cz - reach; z <= cz + reach; z++)
                {
                    float dx = x + width * 0.5f - center.X;
                    float dz = z + depth * 0.5f - center.Z;
                    float distance = MathF.Sqrt(dx * dx + dz * dz);
                    if (distance <= radius && (minDistance <= 0f || distance > minDistance))
                    {
                        gathered[count++] = (distance, new Spot(x, z, facing));
                        rings[(int)distance + 1]++;
                    }
                }
            }
        }
        // Counts to starts: ring r runs from rings[r] to rings[r + 1].
        for (int ring = 1; ring <= ringCount; ring++)
        {
            rings[ring] += rings[ring - 1];
        }
        var next = new int[ringCount];
        Array.Copy(rings, next, ringCount);
        (float Distance, Spot Spot)[] ordered = _ordered!;
        for (int i = 0; i < count; i++)
        {
            ordered[next[(int)gathered[i].Distance]++] = gathered[i];
        }
        return ringCount;
    }

    public static bool Fits(Simulation sim, BuildingType type, Spot spot, bool requireOnline, Func<Spot, Vector3, bool>? accept = null)
    {
        BuildingDef def = BuildingDefs.For(type);
        if (!sim.IsExplored(Simulation.MapCellOf(spot.X), Simulation.MapCellOf(spot.Z)))
        {
            return false;
        }
        if (!sim.CanPlace(type, spot.X, spot.Z, spot.Facing))
        {
            return false;
        }
        if (accept is not null && !accept(spot, def.Center(spot.X, spot.Z, spot.Facing)))
        {
            return false;
        }
        if (!ClearRing(sim, type, spot))
        {
            return false;
        }
        return !requireOnline || sim.WouldBeOnline(type, spot.X, spot.Z, spot.Facing);
    }

    /// <summary>
    /// Whether no building or field touches the ring of cells around the footprint, but for a
    /// motherlode the building's family works: its deep level has to stand against one.
    /// </summary>
    public static bool ClearRing(Simulation sim, BuildingType type, Spot spot)
    {
        (int width, int depth) = BuildingDefs.For(type).Footprint(spot.Facing);
        for (int x = spot.X - 1; x <= spot.X + width; x++)
        {
            for (int z = spot.Z - 1; z <= spot.Z + depth; z++)
            {
                bool ring = x == spot.X - 1 || x == spot.X + width || z == spot.Z - 1 || z == spot.Z + depth;
                if (ring && (sim.BuildingAt(x, z) is not null || sim.FieldAt(x, z) is ResourceField field && !WorksMotherlode(type, field)))
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static bool WorksMotherlode(BuildingType type, ResourceField field)
    {
        return field.Motherlode is MotherlodeType kind && MotherlodeDefs.For(kind).WorkedBy == type;
    }
}
