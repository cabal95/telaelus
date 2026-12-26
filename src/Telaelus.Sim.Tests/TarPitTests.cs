using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Xunit;

namespace Telaelus.Sim.Tests;

public class TarPitTests
{
    /// <summary>The Tar Pit is Ice's own: a change made for it moves nothing on the other planets. Record these again only when a change means to alter their ground.</summary>
    [Theory]
    [InlineData("Starter", 1, "3473DBFAB71DBE50")]
    [InlineData("Starter", 7, "0D49C26F2A95FB77")]
    [InlineData("Barren", 1, "1BCE448FDD4CDE12")]
    [InlineData("Barren", 7, "39649A63295FF656")]
    public void OtherPlanets_KeepTheirRecordedGround(string planet, int seed, string hash)
    {
        Assert.Equal(hash, HashOf(new WorldGenerator(seed, PlanetDefs.Named(planet)), 3));
    }

    /// <summary>World 1's pit was cut off by water in the trial that had no rule about walking to it.</summary>
    [Fact]
    public void EveryIceWorld_HasATarPit_ThePlayerCanWalkTo()
    {
        Parallel.For(1, 49, seed =>
        {
            var generator = new WorldGenerator(seed, PlanetDefs.Ice);
            (MotherlodeType kind, int x, int z) = Assert.NotNull(generator.SureMotherlode);
            Assert.Equal(MotherlodeType.TarPit, kind);
            (int sx, int sz) = generator.SpawnCell;
            Assert.InRange(Math.Sqrt((x + 1 - sx) * (x + 1 - sx) + (z + 1 - sz) * (z + 1 - sz)), 60, 150);

            var chunks = new Dictionary<(int, int), GeneratedChunk>();
            GeneratedChunk ChunkAt(int cx, int cz)
            {
                if (!chunks.TryGetValue((cx, cz), out GeneratedChunk? made))
                {
                    chunks[(cx, cz)] = made = generator.Generate(cx, cz);
                }
                return made;
            }
            GeneratedChunk home = ChunkAt(Chunk.Of(x), Chunk.Of(z));
            Assert.Equal((kind, x, z), Assert.Single(home.Motherlodes));
            Assert.DoesNotContain(home.Fields, f => f.MapX >= x - 1 && f.MapX <= x + 2 && f.MapZ >= z - 1 && f.MapZ <= z + 2);
            for (int cell = 0; cell < 4; cell++)
            {
                Assert.Equal(BiomeType.Tundra, generator.BiomeAt(x + cell % 2, z + cell / 2));
            }
            Assert.True(Walks(ChunkAt, (sx, sz), (x, z)), $"world {seed}: no way on foot to the pit at {x}, {z}");
        });
    }

    /// <summary>These two start in a small pocket of land with no Tundra as far out as a pit usually lies.</summary>
    [Theory]
    [InlineData(1387)]
    [InlineData(1489)]
    public void AStartOnASmallIsland_HasItsPitNearer(int seed)
    {
        var generator = new WorldGenerator(seed, PlanetDefs.Ice);
        (MotherlodeType kind, int x, int z) = Assert.NotNull(generator.SureMotherlode);
        (int sx, int sz) = generator.SpawnCell;
        Assert.InRange(Math.Sqrt((x + 1 - sx) * (x + 1 - sx) + (z + 1 - sz) * (z + 1 - sz)), 24, 60);
        Assert.Equal((kind, x, z), Assert.Single(generator.Generate(Chunk.Of(x), Chunk.Of(z)).Motherlodes));
    }

    [Fact]
    public void ThePit_IsTheSameWhateverOrderChunksAreMadeIn()
    {
        var first = new WorldGenerator(5, PlanetDefs.Ice);
        (MotherlodeType _, int x, int z) = Assert.NotNull(first.SureMotherlode);
        (int cx, int cz) = (Chunk.Of(x), Chunk.Of(z));
        var second = new WorldGenerator(5, PlanetDefs.Ice);
        for (int dx = 2; dx >= -2; dx--)
        {
            for (int dz = 2; dz >= -2; dz--)
            {
                if (dx != 0 || dz != 0)
                {
                    second.Generate(cx + dx, cz + dz);
                }
            }
        }

        Assert.Equal(first.SureMotherlode, second.SureMotherlode);
        GeneratedChunk a = first.Generate(cx, cz);
        GeneratedChunk b = second.Generate(cx, cz);
        Assert.Equal(a.Fields, b.Fields);
        Assert.Equal(a.Motherlodes, b.Motherlodes);
    }

    [Fact]
    public void OnlyIceWorlds_HoldTarPits_AndSomeByChance()
    {
        int Pits(PlanetDef planet, int seed)
        {
            var generator = new WorldGenerator(seed, planet);
            return Enumerable.Range(0, 225).SelectMany(i => generator.Generate(i % 15 - 7, i / 15 - 7).Motherlodes).Count(m => m.Kind == MotherlodeType.TarPit);
        }

        Assert.Equal(0, Pits(PlanetDefs.Starter, 1) + Pits(PlanetDefs.Barren, 1));
        Assert.InRange(Pits(PlanetDefs.Ice, 1), 2, 60);
    }

    private static bool Walks(Func<int, int, GeneratedChunk> chunkAt, (int X, int Z) from, (int X, int Z) to)
    {
        var seen = new HashSet<(int X, int Z)> { from };
        var queue = new Queue<(int X, int Z)>(seen);
        while (queue.TryDequeue(out (int X, int Z) at))
        {
            if (at == to)
            {
                return true;
            }
            foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                (int X, int Z) next = (at.X + dx, at.Z + dz);
                Chunk chunk = chunkAt(Chunk.Of(next.X), Chunk.Of(next.Z)).Chunk;
                int lx = next.X - Chunk.Origin(chunk.ChunkX);
                int lz = next.Z - Chunk.Origin(chunk.ChunkZ);
                if (Math.Abs(next.X - from.X) <= 200 && Math.Abs(next.Z - from.Z) <= 200 && TerrainDefs.For(chunk.TerrainAt(lx, lz)).Walkable
                    && chunk.FeatureAt(lx, lz) == MapFeature.None && seen.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }
        return false;
    }

    private static string HashOf(WorldGenerator generator, int radius)
    {
        var text = new StringBuilder();
        for (int cx = -radius; cx <= radius; cx++)
        {
            for (int cz = -radius; cz <= radius; cz++)
            {
                GeneratedChunk made = generator.Generate(cx, cz);
                for (int x = 0; x < Chunk.Size; x++)
                {
                    for (int z = 0; z < Chunk.Size; z++)
                    {
                        text.Append((int)made.Chunk.BiomeAt(x, z)).Append((int)made.Chunk.TerrainAt(x, z)).Append((int)made.Chunk.FeatureAt(x, z));
                    }
                }
                text.AppendJoin(';', made.Fields).AppendJoin(';', made.Motherlodes);
            }
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }
}
