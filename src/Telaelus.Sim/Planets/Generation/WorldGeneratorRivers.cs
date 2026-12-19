using System;
using System.Collections.Generic;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Sim.Planets.Generation;

/// <summary>
/// Rivers, traced downhill from upland sources. A river steps from a cell to its lowest lower
/// edge neighbour on the routing field that may hold a river, flows into water beside it, and ends
/// where neither is left or at <see cref="RiverMaxLength"/>. The step depends only on the cell, so
/// every river is a function of world position: each chunk traces the sources that can reach it
/// and marks its own cells, rivers cross chunk borders exactly, and two rivers that meet follow the
/// same path on. See the World Generation blueprint.
/// </summary>
public sealed partial class WorldGenerator
{
    /// <summary>Map cells between river source candidates: one hashed candidate per square of this side.</summary>
    public const int RiverSourceSpacing = 48;

    /// <summary>The chance a source candidate is kept.</summary>
    public const float RiverSourceChance = 0.8f;

    /// <summary>A source must be at least this high on the routing field (uplands).</summary>
    public const float RiverSourceMinRoute = 0.1f;

    /// <summary>A river stops after this many cells; it also bounds how far a chunk looks for sources.</summary>
    public const int RiverMaxLength = 300;

    /// <summary>A river shorter than this is dropped, so dips and ponds near a source leave no stubs.</summary>
    public const int RiverMinLength = 60;

    private const int SaltRoute = 14000;
    private const int SaltRouteDetail = 14100;
    private const int SaltRiverSource = 15000;

    /// <summary>What a map cell is to a river: open land it may run on, water it flows into, or neither.</summary>
    private enum RiverGround : byte
    {
        Open,
        Water,
        Blocked
    }

    private static readonly Facing[] RiverEdges = { Facing.North, Facing.East, Facing.South, Facing.West };

    private readonly object _riverLock = new();
    private readonly Dictionary<(int X, int Z), RiverGround> _riverGround = new();
    private readonly Dictionary<(int I, int J), (int X, int Z)[]?> _riverTraces = new();

    /// <summary>The routing field rivers run down: broad, smooth elevation, with a little detail so straight runs bend.</summary>
    private float RouteAt(int x, int z)
    {
        return Noise.Fbm(Seed, SaltRoute, x, z, 220f, 2) + 0.06f * Noise.Fbm(Seed, SaltRouteDetail, x, z, 24f, 1);
    }

    /// <summary>
    /// A map cell as rivers see it, from the same rules the chunk pipeline uses: water (the base
    /// terrain is water), blocked (the spawn clearing, terrain that takes no features, a salt flat,
    /// a mountain), else open.
    /// </summary>
    private RiverGround RiverGroundAt(int x, int z)
    {
        if (_riverGround.TryGetValue((x, z), out RiverGround known))
        {
            return known;
        }
        RiverGround ground;
        BiomeType biome = BiomeAt(x, z);
        TerrainType terrain = BaseTerrainAt(x, z, biome);
        if (TerrainDefs.IsWater(terrain))
        {
            ground = RiverGround.Water;
        }
        else if (InSpawnClearing(x, z) || !TerrainDefs.For(terrain).TakesFeatures
            || SaltFlatAt(x, z) || MountainAt(x, z, biome, terrain))
        {
            ground = RiverGround.Blocked;
        }
        else
        {
            ground = RiverGround.Open;
        }
        _riverGround[(x, z)] = ground;
        return ground;
    }

    /// <summary>Whether a map cell becomes salt flat, by the rule <see cref="WithSaltFlats"/> applies over a chunk.</summary>
    private bool SaltFlatAt(int x, int z)
    {
        if (!SaltFlatCandidate(x, z))
        {
            return false;
        }
        for (int dx = -1; dx <= 0; dx++)
        {
            for (int dz = -1; dz <= 0; dz++)
            {
                if (SaltFlatCandidate(x + dx, z + dz) && SaltFlatCandidate(x + dx + 1, z + dz)
                    && SaltFlatCandidate(x + dx, z + dz + 1) && SaltFlatCandidate(x + dx + 1, z + dz + 1))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private bool SaltFlatCandidate(int x, int z)
    {
        if (!DesertSand(x, z) || !InSaltFlatSite(x, z))
        {
            return false;
        }
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                if (!DesertSand(x + dx, z + dz))
                {
                    return false;
                }
            }
        }
        return true;
    }

    private bool DesertSand(int x, int z)
    {
        return BiomeAt(x, z) == BiomeType.Desert && BaseTerrainAt(x, z, BiomeType.Desert) == TerrainType.Sand;
    }

    /// <summary>
    /// Where a river at a cell goes next: into water beside it (the first in North, East, South,
    /// West order); else down the steeper axis of the routing field's slope there, when that
    /// neighbour is open and lower (so rivers run straight for long stretches and turn where the
    /// slope does, rather than zigzag down a diagonal); else to its lowest open edge neighbour lower
    /// than it; null when none is lower.
    /// </summary>
    private (Facing Edge, bool IntoWater)? RiverStep(int x, int z)
    {
        foreach (Facing edge in RiverEdges)
        {
            (int dx, int dz) = Simulation.EdgeOffset(edge);
            if (RiverGroundAt(x + dx, z + dz) == RiverGround.Water)
            {
                return (edge, true);
            }
        }
        float here = RouteAt(x, z);
        float east = RouteAt(x + 1, z);
        float west = RouteAt(x - 1, z);
        float south = RouteAt(x, z + 1);
        float north = RouteAt(x, z - 1);
        float slopeX = east - west;
        float slopeZ = south - north;
        Facing steep = MathF.Abs(slopeX) >= MathF.Abs(slopeZ)
            ? (slopeX > 0 ? Facing.West : Facing.East)
            : (slopeZ > 0 ? Facing.North : Facing.South);
        if (Open(steep, out float steepRoute) && steepRoute < here)
        {
            return (steep, false);
        }
        Facing? best = null;
        float bestRoute = here;
        foreach (Facing edge in RiverEdges)
        {
            if (Open(edge, out float route) && route < bestRoute)
            {
                bestRoute = route;
                best = edge;
            }
        }
        return best is Facing down ? (down, false) : null;

        bool Open(Facing edge, out float route)
        {
            route = edge switch
            {
                Facing.East => east,
                Facing.West => west,
                Facing.South => south,
                _ => north
            };
            (int dx, int dz) = Simulation.EdgeOffset(edge);
            return RiverGroundAt(x + dx, z + dz) == RiverGround.Open;
        }
    }

    /// <summary>
    /// A river cell's flow: its next step; at a river's end, toward its lowest neighbour that is not
    /// a river flowing into it (so it ends there, an End or a Pool, and never flows back up a river).
    /// </summary>
    private Facing RiverFlowAt(int x, int z, HashSet<(int X, int Z)> river)
    {
        if (RiverStep(x, z) is (Facing next, _))
        {
            return next;
        }
        Facing? lowest = null;
        float lowestRoute = float.MaxValue;
        Facing anyLowest = Facing.North;
        float anyLowestRoute = float.MaxValue;
        foreach (Facing edge in RiverEdges)
        {
            (int dx, int dz) = Simulation.EdgeOffset(edge);
            float route = RouteAt(x + dx, z + dz);
            if (route < anyLowestRoute)
            {
                anyLowestRoute = route;
                anyLowest = edge;
            }
            if (route < lowestRoute && !(river.Contains((x + dx, z + dz)) && StepsInto(x + dx, z + dz, x, z)))
            {
                lowestRoute = route;
                lowest = edge;
            }
        }
        return lowest ?? anyLowest;
    }

    /// <summary>Whether a river at one cell steps into another.</summary>
    private bool StepsInto(int x, int z, int toX, int toZ)
    {
        if (RiverStep(x, z) is not (Facing edge, _))
        {
            return false;
        }
        (int dx, int dz) = Simulation.EdgeOffset(edge);
        return x + dx == toX && z + dz == toZ;
    }

    /// <summary>The source square's kept source cell, or null.</summary>
    private (int X, int Z)? RiverSource(int i, int j)
    {
        if (Noise.Hash01(Seed, SaltRiverSource, i, j) >= RiverSourceChance)
        {
            return null;
        }
        int x = i * RiverSourceSpacing + (int)(Noise.Hash01(Seed, SaltRiverSource + 1, i, j) * RiverSourceSpacing);
        int z = j * RiverSourceSpacing + (int)(Noise.Hash01(Seed, SaltRiverSource + 2, i, j) * RiverSourceSpacing);
        if (RiverGroundAt(x, z) != RiverGround.Open || RouteAt(x, z) < RiverSourceMinRoute)
        {
            return null;
        }
        return (x, z);
    }

    /// <summary>The cells of a source square's river, from its source down, or null when it has none (no source, or shorter than <see cref="RiverMinLength"/>).</summary>
    private (int X, int Z)[]? RiverTrace(int i, int j)
    {
        if (_riverTraces.TryGetValue((i, j), out (int X, int Z)[]? known))
        {
            return known;
        }
        (int X, int Z)[]? trace = null;
        if (RiverSource(i, j) is (int sx, int sz))
        {
            var cells = new List<(int X, int Z)>();
            int x = sx;
            int z = sz;
            while (cells.Count < RiverMaxLength)
            {
                cells.Add((x, z));
                if (RiverStep(x, z) is not (Facing edge, bool water))
                {
                    break;
                }
                if (water)
                {
                    break;
                }
                (int dx, int dz) = Simulation.EdgeOffset(edge);
                x += dx;
                z += dz;
            }
            if (cells.Count >= RiverMinLength)
            {
                trace = cells.ToArray();
            }
        }
        _riverTraces[(i, j)] = trace;
        return trace;
    }

    /// <summary>Every river cell in a block of map cells (inclusive), with its flow.</summary>
    private Dictionary<(int X, int Z), Facing> RiverCellsIn(int minX, int minZ, int maxX, int maxZ)
    {
        // One cell more on every side, so a river's end can see which neighbours are river.
        var river = new HashSet<(int X, int Z)>();
        int i0 = (int)MathF.Floor((float)(minX - 1 - RiverMaxLength) / RiverSourceSpacing);
        int i1 = (int)MathF.Floor((float)(maxX + 1 + RiverMaxLength) / RiverSourceSpacing);
        int j0 = (int)MathF.Floor((float)(minZ - 1 - RiverMaxLength) / RiverSourceSpacing);
        int j1 = (int)MathF.Floor((float)(maxZ + 1 + RiverMaxLength) / RiverSourceSpacing);
        var result = new Dictionary<(int X, int Z), Facing>();
        lock (_riverLock)
        {
            for (int i = i0; i <= i1; i++)
            {
                for (int j = j0; j <= j1; j++)
                {
                    if (RiverTrace(i, j) is not (int X, int Z)[] trace)
                    {
                        continue;
                    }
                    foreach ((int x, int z) in trace)
                    {
                        if (x >= minX - 1 && x <= maxX + 1 && z >= minZ - 1 && z <= maxZ + 1)
                        {
                            river.Add((x, z));
                        }
                    }
                }
            }
            foreach ((int x, int z) in river)
            {
                if (x >= minX && x <= maxX && z >= minZ && z <= maxZ)
                {
                    result[(x, z)] = RiverFlowAt(x, z, river);
                }
            }
        }
        return result;
    }

    /// <summary>Forgets every traced river and cell, when the spawn (and so the clearing and the spawn site's biome) moves.</summary>
    private void ForgetRivers()
    {
        lock (_riverLock)
        {
            _riverGround.Clear();
            _riverTraces.Clear();
        }
    }
}
