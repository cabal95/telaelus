using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim;

namespace Telaelus.Bots.Bot;

/// <summary>A building spot: an anchor fine cell and a facing.</summary>
public readonly record struct Spot(int X, int Z, Facing Facing);

/// <summary>
/// The placement search. Candidate anchors are searched outward from a center, nearest first; a
/// candidate must pass the sim's <c>CanPlace</c>, be online when asked (<c>WouldBeOnline</c>), meet
/// the caller's test, and leave a clear ring one fine cell wide around its footprint (no building
/// or field on the ring). Among the candidates within 10% of the nearest one, the Ties stream picks.
/// </summary>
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

    public static Spot? Find(Simulation sim, BotRandom random, BuildingType type, Vector3 center, float radius,
        bool requireOnline, Func<Spot, Vector3, bool>? accept = null)
    {
        // Sand is kept for the buildings that need it while anywhere else fits.
        if (BuildingDefs.For(type).Placement != Telaelus.Sim.Placement.OnSand
            && Search(sim, random, type, center, radius, requireOnline, accept, avoidSand: true) is Spot clear)
        {
            return clear;
        }
        return Search(sim, random, type, center, radius, requireOnline, accept, avoidSand: false);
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

    private static Spot? Search(Simulation sim, BotRandom random, BuildingType type, Vector3 center, float radius,
        bool requireOnline, Func<Spot, Vector3, bool>? accept, bool avoidSand)
    {
        BuildingDef def = BuildingDefs.For(type);
        var candidates = new List<(float Distance, Spot Spot)>();
        int reach = (int)MathF.Ceiling(radius) + Math.Max(def.Width, def.Depth);
        int cx = (int)MathF.Floor(center.X);
        int cz = (int)MathF.Floor(center.Z);
        foreach (Facing facing in def.Placement == Telaelus.Sim.Placement.FacingWater ? AllFacings : Facings)
        {
            (int width, int depth) = def.Footprint(facing);
            for (int x = cx - reach; x <= cx + reach; x++)
            {
                for (int z = cz - reach; z <= cz + reach; z++)
                {
                    float dx = x + width * 0.5f - center.X;
                    float dz = z + depth * 0.5f - center.Z;
                    float distance = MathF.Sqrt(dx * dx + dz * dz);
                    if (distance <= radius)
                    {
                        candidates.Add((distance, new Spot(x, z, facing)));
                    }
                }
            }
        }
        candidates.Sort((a, b) =>
        {
            int byDistance = a.Distance.CompareTo(b.Distance);
            if (byDistance != 0)
            {
                return byDistance;
            }
            return (a.Spot.X, a.Spot.Z, a.Spot.Facing).CompareTo((b.Spot.X, b.Spot.Z, b.Spot.Facing));
        });

        var found = new List<Spot>();
        float first = -1f;
        foreach ((float distance, Spot spot) in candidates)
        {
            if (first >= 0f && distance > first * 1.1f + 0.5f)
            {
                break;
            }
            if ((avoidSand && OnSand(sim, def, spot)) || !Fits(sim, type, spot, requireOnline, accept))
            {
                continue;
            }
            if (first < 0f)
            {
                first = distance;
            }
            found.Add(spot);
            if (found.Count >= MaxTies)
            {
                break;
            }
        }
        return found.Count == 0 ? null : found[random.Pick(BotStream.Ties, found.Count)];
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
        if (!ClearRing(sim, def, spot))
        {
            return false;
        }
        return !requireOnline || sim.WouldBeOnline(type, spot.X, spot.Z, spot.Facing);
    }

    /// <summary>Whether no building or field touches the ring of cells around the footprint.</summary>
    public static bool ClearRing(Simulation sim, BuildingDef def, Spot spot)
    {
        (int width, int depth) = def.Footprint(spot.Facing);
        for (int x = spot.X - 1; x <= spot.X + width; x++)
        {
            for (int z = spot.Z - 1; z <= spot.Z + depth; z++)
            {
                bool ring = x == spot.X - 1 || x == spot.X + width || z == spot.Z - 1 || z == spot.Z + depth;
                if (ring && (sim.BuildingAt(x, z) is not null || sim.FieldAt(x, z) is not null))
                {
                    return false;
                }
            }
        }
        return true;
    }
}
