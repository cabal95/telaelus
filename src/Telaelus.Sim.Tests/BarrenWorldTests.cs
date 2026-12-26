using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;

namespace Telaelus.Sim.Tests;

/// <summary>Barren worlds have no Grassland, only a little grass in the Highlands, and dead trees for Wood.</summary>
public class BarrenWorldTests
{
    [Theory]
    [InlineData(1, 0)]
    [InlineData(7, 0)]
    [InlineData(1594829997, 0)]
    [InlineData(1, 40)]
    [InlineData(7, -60)]
    public void ABarrenWorld_HasNoGrassland_AndNoStandingWater(int seed, int chunksOut)
    {
        var generator = new WorldGenerator(seed, PlanetDefs.Barren);
        foreach (Chunk chunk in Chunks(generator, chunksOut, 3))
        {
            foreach ((int x, int z) in Cells())
            {
                Assert.Contains(chunk.BiomeAt(x, z), PlanetDefs.Barren.BiomeWeights.Keys);
                Assert.NotEqual(BiomeType.Grassland, chunk.BiomeAt(x, z));
                Assert.NotEqual(TerrainType.ShallowWater, chunk.TerrainAt(x, z));
                Assert.NotEqual(TerrainType.DeepWater, chunk.TerrainAt(x, z));
            }
        }
    }

    [Fact]
    public void NoClimateAnywhere_BringsGrasslandToABarrenWorld()
    {
        // Ground no band takes is rare (about one cell in 10,000) and far out, so this samples widely.
        var generator = new WorldGenerator(3, PlanetDefs.Barren);
        for (int x = -12000; x <= 12000; x += 40)
        {
            for (int z = -12000; z <= 12000; z += 40)
            {
                Assert.NotEqual(BiomeType.Grassland, generator.BiomeAt(x, z));
            }
        }
    }

    [Fact]
    public void BarrenHighlands_KeepALittleGrass()
    {
        double barren = HighlandsGrass(PlanetDefs.Barren);
        double temperate = HighlandsGrass(PlanetDefs.Starter);

        Assert.InRange(barren, 0.01, 0.06);
        Assert.InRange(temperate, 0.12, 0.28);
    }

    [Fact]
    public void VolcanicAndHighlandsGround_HoldDeadTreesOf35Wood()
    {
        var found = new Dictionary<BiomeType, int>();
        for (int seed = 1; seed <= 4; seed++)
        {
            var sim = new Simulation(WorldSettings.Generated(seed) with
            {
                Planet = PlanetDefs.Barren
            });
            foreach (int cx in Enumerable.Range(-2, 5))
            {
                foreach (int cz in Enumerable.Range(-2, 5))
                {
                    sim.MapTerrainAt(Chunk.Origin(cx), Chunk.Origin(cz));
                }
            }
            foreach (ResourceField field in sim.Fields.Where(f => f.Type == ResourceType.Wood))
            {
                BiomeType biome = sim.MapBiomeAt(field.MapX, field.MapZ);
                Assert.Equal(35f, field.InitialAmount);
                found[biome] = found.GetValueOrDefault(biome) + 1;
            }
        }
        Assert.Equal(new[] { BiomeType.Highlands, BiomeType.Volcanic }.Order(), found.Keys.Order());
        Assert.All(found.Values, count => Assert.InRange(count, 20, 1000));
    }

    [Fact]
    public void OnlyBarrenHighlands_HoldDeadTrees()
    {
        foreach (PlanetDef planet in new[] { PlanetDefs.Starter, PlanetDefs.Ice })
        {
            var generator = new WorldGenerator(1, planet);
            for (int cx = -3; cx <= 3; cx++)
            {
                for (int cz = -3; cz <= 3; cz++)
                {
                    GeneratedChunk made = generator.Generate(cx, cz);
                    Assert.DoesNotContain(made.Fields, f => f.Type == ResourceType.Wood
                        && made.Chunk.BiomeAt(f.MapX - Chunk.Origin(cx), f.MapZ - Chunk.Origin(cz)) == BiomeType.Highlands);
                }
            }
        }
    }

    [Fact]
    public void ABarrenSaveWithGrassland_KeepsItsGround_AndExploresNewGroundWithoutAny()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "barren-with-grassland.save");
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);

        Assert.Equal("Barren", sim.Planet.Name);
        // Two of the old start's fields held 350 whatever their biome; they are still there.
        Assert.Contains(sim.Fields, f => f.InitialAmount == 350f && f.Type == ResourceType.Wood);
        var before = sim.Fields.Select(f => (f.Type, f.MapX, f.MapZ, f.Amount)).ToList();

        int far = Chunk.Origin(20);
        Assert.False(sim.IsChunkGenerated(20, 20));
        Assert.NotEqual(BiomeType.Grassland, sim.MapBiomeAt(far, far));
        sim.Step(1.0 / 60.0);

        Assert.True(sim.IsChunkGenerated(20, 20));
        Assert.Equal(before.Select(f => (f.Type, f.MapX, f.MapZ)), sim.Fields.Take(before.Count).Select(f => (f.Type, f.MapX, f.MapZ)));
    }

    private static double HighlandsGrass(PlanetDef planet)
    {
        int highlands = 0;
        int grass = 0;
        for (int seed = 1; seed <= 6; seed++)
        {
            foreach (Chunk chunk in Chunks(new WorldGenerator(seed, planet), 0, 2))
            {
                foreach ((int x, int z) in Cells().Where(c => chunk.BiomeAt(c.X, c.Z) == BiomeType.Highlands))
                {
                    highlands++;
                    if (chunk.TerrainAt(x, z) == TerrainType.Grass)
                    {
                        grass++;
                    }
                }
            }
        }
        return grass / (double)highlands;
    }

    private static IEnumerable<Chunk> Chunks(WorldGenerator generator, int center, int radius)
    {
        for (int cx = center - radius; cx <= center + radius; cx++)
        {
            for (int cz = center - radius; cz <= center + radius; cz++)
            {
                yield return generator.Generate(cx, cz).Chunk;
            }
        }
    }

    private static IEnumerable<(int X, int Z)> Cells()
    {
        return Enumerable.Range(0, Chunk.Size * Chunk.Size).Select(i => (i / Chunk.Size, i % Chunk.Size));
    }
}
