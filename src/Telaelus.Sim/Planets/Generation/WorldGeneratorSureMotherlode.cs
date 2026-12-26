using System;
using System.Collections.Generic;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Sim.Planets.Generation;

/// <summary>
/// The motherlode a planet's worlds always hold (<see cref="PlanetDef.OwnMotherlode"/>): one block,
/// chosen with the spawn, on ground the player can walk to from it.
/// </summary>
public sealed partial class WorldGenerator
{
    /// <summary>The sure motherlode lies this many map cells from the spawn or more...</summary>
    public const int SureMotherlodeMin = 60;

    /// <summary>...and this many or fewer, widening by a chunk at a time up to <see cref="SureMotherlodeLimit"/> when nothing in reach fits.</summary>
    public const int SureMotherlodeMax = 150;

    public const int SureMotherlodeLimit = 600;

    /// <summary>The planet's sure motherlode in this world, or null when the planet names none.</summary>
    public (MotherlodeType Kind, int MapX, int MapZ)? SureMotherlode { get; private set; }

    /// <summary>
    /// Chooses the sure motherlode's block: the chunks the player can walk to are tried in an order
    /// hashed from the seed, and the first with a block that fits gives the one with the lowest cell
    /// hash. Only terrain, mountains, and rivers bar the walk: a field can be walked round or worked out.
    /// </summary>
    private void PlaceSureMotherlode()
    {
        if (Planet.OwnMotherlode is not MotherlodeType kind)
        {
            return;
        }
        var ground = new Dictionary<(int, int), Chunk>();
        foreach (((int, int) key, GeneratedChunk ready) in _ready)
        {
            ground[key] = ready.Chunk;
        }
        IReadOnlyList<BiomeType> biomes = MotherlodeDefs.For(kind).Biomes;
        // A start on a small island or in a walled-in pocket takes it nearer, on whatever ground there is.
        SureMotherlode = FindSureBlock(kind, new SureRule(SureMotherlodeMin, biomes), ground)
            ?? FindSureBlock(kind, new SureRule(MotherlodeSpawnDistance, null), ground);
        if (SureMotherlode is (MotherlodeType, int, int) sure)
        {
            // A chunk already made for the spawn check was made without it.
            (int, int) key = (Chunk.Of(sure.MapX), Chunk.Of(sure.MapZ));
            if (_ready.ContainsKey(key))
            {
                _ready[key] = Make(key.Item1, key.Item2);
            }
        }
    }

    /// <summary>Where the sure motherlode may lie: how near the spawn, and in which biomes (null for any).</summary>
    private sealed record SureRule(int Nearest, IReadOnlyList<BiomeType>? Biomes);

    private (MotherlodeType, int, int)? FindSureBlock(MotherlodeType kind, SureRule rule, Dictionary<(int, int), Chunk> ground)
    {
        for (int limit = SureMotherlodeMax; limit <= SureMotherlodeLimit; limit += Chunk.Size)
        {
            HashSet<(int X, int Z)> walked = WalkFromSpawn(limit, ground);
            var chunks = new List<(int X, int Z)>(ground.Keys);
            chunks.Sort((a, b) => (Noise.Hash01(Seed, SaltSureMotherlode, a.X, a.Z), a).CompareTo((Noise.Hash01(Seed, SaltSureMotherlode, b.X, b.Z), b)));
            foreach ((int X, int Z) key in chunks)
            {
                if (SureBlockIn(ground[key], rule, limit, walked) is (int x, int z))
                {
                    return (kind, x, z);
                }
            }
        }
        return null;
    }

    /// <summary>The block with the lowest cell hash that fits in a chunk, its ring inside the chunk too, or null.</summary>
    private (int X, int Z)? SureBlockIn(Chunk chunk, SureRule rule, int limit, HashSet<(int X, int Z)> walked)
    {
        int ox = Chunk.Origin(chunk.ChunkX);
        int oz = Chunk.Origin(chunk.ChunkZ);

        bool Fits(int lx, int lz)
        {
            return (rule.Biomes is null || ((IList<BiomeType>)rule.Biomes).Contains(chunk.BiomeAt(lx, lz)))
                && chunk.TerrainAt(lx, lz) != TerrainType.SaltFlat
                && walked.Contains((ox + lx, oz + lz));
        }

        float best = float.MaxValue;
        (int, int)? pick = null;
        for (int lx = 1; lx <= Chunk.Size - 3; lx++)
        {
            for (int lz = 1; lz <= Chunk.Size - 3; lz++)
            {
                int dx = ox + lx + 1 - SpawnCell.X;
                int dz = oz + lz + 1 - SpawnCell.Z;
                int squared = dx * dx + dz * dz;
                if (squared < rule.Nearest * rule.Nearest || squared > limit * limit)
                {
                    continue;
                }
                float r = Noise.Hash01(Seed, SaltMotherlodeCell, ox + lx, oz + lz);
                if (r < best && Fits(lx, lz) && Fits(lx + 1, lz) && Fits(lx, lz + 1) && Fits(lx + 1, lz + 1))
                {
                    best = r;
                    pick = (ox + lx, oz + lz);
                }
            }
        }
        return pick;
    }

    /// <summary>
    /// The map cells the player can walk to from the spawn, within a distance of it on each axis,
    /// making the chunks it crosses that are not in <paramref name="ground"/> yet.
    /// </summary>
    private HashSet<(int X, int Z)> WalkFromSpawn(int reach, Dictionary<(int, int), Chunk> ground)
    {
        bool Open(int x, int z)
        {
            (int X, int Z) key = (Chunk.Of(x), Chunk.Of(z));
            if (!ground.TryGetValue(key, out Chunk? chunk))
            {
                chunk = Make(key.X, key.Z).Chunk;
                ground[key] = chunk;
            }
            int lx = x - Chunk.Origin(key.X);
            int lz = z - Chunk.Origin(key.Z);
            return TerrainDefs.For(chunk.TerrainAt(lx, lz)).Walkable && chunk.FeatureAt(lx, lz) == MapFeature.None;
        }

        var seen = new HashSet<(int, int)> { SpawnCell };
        var queue = new Queue<(int X, int Z)>();
        queue.Enqueue(SpawnCell);
        while (queue.Count > 0)
        {
            (int x, int z) = queue.Dequeue();
            foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                (int X, int Z) next = (x + dx, z + dz);
                if (Math.Abs(next.X - SpawnCell.X) <= reach && Math.Abs(next.Z - SpawnCell.Z) <= reach
                    && !seen.Contains(next) && Open(next.X, next.Z))
                {
                    seen.Add(next);
                    queue.Enqueue(next);
                }
            }
        }
        return seen;
    }
}
