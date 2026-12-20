using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class WorldGenTests
{
    private static readonly Facing[] Edges = { Facing.North, Facing.East, Facing.South, Facing.West };

    private static Simulation Generated(int seed)
    {
        return new Simulation(WorldSettings.Generated(seed));
    }

    [Fact]
    public void SameSeed_GivesIdenticalChunks()
    {
        GeneratedChunk a = new WorldGenerator(42, PlanetDefs.Starter).Generate(1, -2);
        GeneratedChunk b = new WorldGenerator(42, PlanetDefs.Starter).Generate(1, -2);
        AssertSame(a, b);

        GeneratedChunk other = new WorldGenerator(43, PlanetDefs.Starter).Generate(1, -2);
        Assert.NotEqual(Snapshot(a), Snapshot(other));
    }

    [Fact]
    public void GenerationOrder_DoesNotChangeChunks()
    {
        var forward = new WorldGenerator(7, PlanetDefs.Starter);
        GeneratedChunk a1 = forward.Generate(0, 0);
        GeneratedChunk b1 = forward.Generate(1, 0);

        var reverse = new WorldGenerator(7, PlanetDefs.Starter);
        GeneratedChunk b2 = reverse.Generate(1, 0);
        GeneratedChunk a2 = reverse.Generate(0, 0);

        AssertSame(a1, a2);
        AssertSame(b1, b2);
    }

    [Fact]
    public void ChunkBiomes_MatchTheGeneratorEverywhere()
    {
        var generator = new WorldGenerator(11, PlanetDefs.Starter);
        GeneratedChunk chunk = generator.Generate(-1, 2);
        for (int x = 0; x < Chunk.Size; x++)
        {
            for (int z = 0; z < Chunk.Size; z++)
            {
                Assert.Equal(generator.BiomeAt(Chunk.Origin(-1) + x, Chunk.Origin(2) + z), chunk.Chunk.BiomeAt(x, z));
            }
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(19)]
    [InlineData(77)]
    public void Rivers_FlowIntoRiversOrWater_AcrossChunkBorders(int seed)
    {
        Simulation sim = Generated(seed);
        int rivers = 0;
        // The 3 x 3 chunks around the spawn, skipping the outer ring of cells.
        for (int mapX = -Chunk.Size + 1; mapX < 2 * Chunk.Size - 1; mapX++)
        {
            for (int mapZ = -Chunk.Size + 1; mapZ < 2 * Chunk.Size - 1; mapZ++)
            {
                if (sim.RiverFlowAt(mapX, mapZ) is not Facing flow)
                {
                    continue;
                }
                rivers++;
                Assert.True(TerrainDefs.For(sim.MapTerrainAt(mapX, mapZ)).TakesFeatures, $"river on {sim.MapTerrainAt(mapX, mapZ)} at ({mapX}, {mapZ})");

                bool besideWater = false;
                foreach (Facing edge in Edges)
                {
                    (int dx, int dz) = Simulation.EdgeOffset(edge);
                    besideWater |= TerrainDefs.IsWater(sim.MapTerrainAt(mapX + dx, mapZ + dz));
                }
                // A river beside water flows into it.
                if (besideWater)
                {
                    (int fx, int fz) = Simulation.EdgeOffset(flow);
                    Assert.True(TerrainDefs.IsWater(sim.MapTerrainAt(mapX + fx, mapZ + fz)), $"river at ({mapX}, {mapZ}) flows {flow} away from the water beside it");
                }
                // Following the flow never comes back round.
                var visited = new HashSet<(int, int)>();
                (int x, int z) = (mapX, mapZ);
                while (sim.RiverFlowAt(x, z) is Facing next && visited.Add((x, z)))
                {
                    (int dx, int dz) = Simulation.EdgeOffset(next);
                    (x, z) = (x + dx, z + dz);
                }
                Assert.True(sim.RiverFlowAt(x, z) is null, $"the river from ({mapX}, {mapZ}) loops at ({x}, {z})");
            }
        }
        Assert.True(rivers > 0, "expected some rivers near the spawn");
    }

    [Fact]
    public void Rivers_AreTheSameWhateverOrderChunksAreMadeIn()
    {
        var chunks = new List<(int X, int Z)>();
        for (int cx = -2; cx <= 2; cx++)
        {
            for (int cz = -2; cz <= 2; cz++)
            {
                chunks.Add((cx, cz));
            }
        }
        var forward = new WorldGenerator(19, PlanetDefs.Starter);
        var reverse = new WorldGenerator(19, PlanetDefs.Starter);
        Dictionary<(int, int), string> a = chunks.ToDictionary(c => c, c => Snapshot(forward.Generate(c.X, c.Z)));
        Dictionary<(int, int), string> b = Enumerable.Reverse(chunks).ToDictionary(c => c, c => Snapshot(reverse.Generate(c.X, c.Z)));

        Assert.All(chunks, c => Assert.Equal(a[c], b[c]));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(19)]
    public void Rivers_JoinAcrossEdgesAndRunLong(int seed)
    {
        var generator = new WorldGenerator(seed, PlanetDefs.Starter);
        const int radius = 3;
        int side = (2 * radius + 1) * Chunk.Size;
        int origin = -radius * Chunk.Size;
        var river = new bool[side, side];
        for (int cx = -radius; cx <= radius; cx++)
        {
            for (int cz = -radius; cz <= radius; cz++)
            {
                Chunk chunk = generator.Generate(cx, cz).Chunk;
                for (int i = 0; i < Chunk.Size; i++)
                {
                    for (int j = 0; j < Chunk.Size; j++)
                    {
                        river[Chunk.Origin(cx) + i - origin, Chunk.Origin(cz) + j - origin] = chunk.FeatureAt(i, j) == MapFeature.River;
                    }
                }
            }
        }

        // Joining across corners finds no more rivers than joining across edges: no diagonal gaps.
        List<int> byEdge = RiverSizes(river, side, corners: false);
        Assert.Equal(byEdge.Count, RiverSizes(river, side, corners: true).Count);
        Assert.True(byEdge.Max() >= 100, $"longest river {byEdge.Max()} cells");
        Assert.All(byEdge, size => Assert.True(size >= 2, "a lone river cell"));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(8, false)] // its spawn moves, so rivers traced for the first candidate are forgotten
    public void Rivers_KeepOffTheSpawnClearingMountainsAndWater(int seed, bool expectRivers)
    {
        var generator = new WorldGenerator(seed, PlanetDefs.Starter);
        (int sx, int sz) = generator.SpawnCell;
        int rivers = 0;
        for (int cx = Chunk.Of(sx) - 2; cx <= Chunk.Of(sx) + 2; cx++)
        {
            for (int cz = Chunk.Of(sz) - 2; cz <= Chunk.Of(sz) + 2; cz++)
            {
                Chunk chunk = generator.Generate(cx, cz).Chunk;
                for (int i = 0; i < Chunk.Size; i++)
                {
                    for (int j = 0; j < Chunk.Size; j++)
                    {
                        if (chunk.FeatureAt(i, j) != MapFeature.River)
                        {
                            continue;
                        }
                        rivers++;
                        int dx = Chunk.Origin(cx) + i - sx;
                        int dz = Chunk.Origin(cz) + j - sz;
                        Assert.True(dx * dx + dz * dz > WorldGenerator.SpawnClearRadius * WorldGenerator.SpawnClearRadius, "river in the spawn clearing");
                        Assert.True(TerrainDefs.For(chunk.TerrainAt(i, j)).TakesFeatures, $"river on {chunk.TerrainAt(i, j)}");
                    }
                }
            }
        }
        Assert.True(!expectRivers || rivers > 0, "expected some rivers");
    }

    private static List<int> RiverSizes(bool[,] river, int side, bool corners)
    {
        var steps = new List<(int, int)> { (1, 0), (-1, 0), (0, 1), (0, -1) };
        if (corners)
        {
            steps.AddRange(new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) });
        }
        var sizes = new List<int>();
        var seen = new bool[side, side];
        for (int x = 0; x < side; x++)
        {
            for (int z = 0; z < side; z++)
            {
                if (!river[x, z] || seen[x, z])
                {
                    continue;
                }
                var queue = new Queue<(int X, int Z)>();
                queue.Enqueue((x, z));
                seen[x, z] = true;
                int size = 0;
                while (queue.Count > 0)
                {
                    (int a, int b) = queue.Dequeue();
                    size++;
                    foreach ((int dx, int dz) in steps)
                    {
                        int p = a + dx;
                        int q = b + dz;
                        if (p >= 0 && q >= 0 && p < side && q < side && river[p, q] && !seen[p, q])
                        {
                            seen[p, q] = true;
                            queue.Enqueue((p, q));
                        }
                    }
                }
                sizes.Add(size);
            }
        }
        return sizes;
    }

    [Fact]
    public void Spawn_IsOpenGround()
    {
        var generator = new WorldGenerator(1, PlanetDefs.Starter);
        (int sx, int sz) = generator.SpawnCell;
        Assert.Equal((Chunk.Size / 2, Chunk.Size / 2), (sx, sz));
        AssertOpenClearing(generator, sx, sz);

        Simulation sim = Generated(1);
        (int px, int pz) = Simulation.CellAt(sim.Player.Position.X, sim.Player.Position.Z);
        Assert.Equal((sx, sz), (Simulation.MapCellOf(px), Simulation.MapCellOf(pz)));
        Assert.True(sim.IsWalkable(px, pz));
    }

    [Fact]
    public void Spawn_MovesWhenTheCenterHasNoExit()
    {
        // Seed 8's center of chunk (0, 0) is walled in; the second candidate has an exit.
        var generator = new WorldGenerator(8, PlanetDefs.Starter);
        Assert.Equal(2, generator.SpawnAttemptsUsed);
        Assert.NotEqual((Chunk.Size / 2, Chunk.Size / 2), generator.SpawnCell);
        AssertOpenClearing(generator, generator.SpawnCell.X, generator.SpawnCell.Z);
    }

    [Fact]
    public void Spawn_StandsOnItsRegionsOwnBiome()
    {
        // Seed 3's spawn region is Forest, and the HQ is built on its grass.
        var forest = new WorldGenerator(3, PlanetDefs.Starter);
        Assert.Equal(1, forest.SpawnAttemptsUsed);
        Assert.Equal(BiomeType.Forest, forest.Generate(0, 0).Chunk.BiomeAt(Chunk.Size / 2, Chunk.Size / 2));
        AssertOpenClearing(forest, forest.SpawnCell.X, forest.SpawnCell.Z);
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(7, 2)]
    public void Spawn_MovesOffARegionNothingIsBuiltOn(int seed, int attempts)
    {
        // Seed 2's chunk (0, 0) center is Ocean and seed 7's is Swamp Mud: the next candidate stands on buildable ground.
        var generator = new WorldGenerator(seed, PlanetDefs.Starter);
        Assert.Equal(attempts, generator.SpawnAttemptsUsed);
        AssertOpenClearing(generator, generator.SpawnCell.X, generator.SpawnCell.Z);
    }

    [Fact]
    public void FindSpawn_TakesTheFirstCandidateWithAnExit_OrSettlesForTheLast()
    {
        ((int X, int Z) Cell, int Attempts) found = WorldGenerator.FindSpawn(i => (i, 0), c => c.X == 3, 100);
        Assert.Equal((3, 0), found.Cell);
        Assert.Equal(4, found.Attempts);

        ((int X, int Z) Cell, int Attempts) none = WorldGenerator.FindSpawn(i => (i, 0), _ => false, 100);
        Assert.Equal((99, 0), none.Cell);
        Assert.Equal(100, none.Attempts);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public void Deposits_SitOnFreeWalkableCells_ApartAndFromTheirBiome(int seed)
    {
        Simulation sim = Generated(seed);
        var fieldCells = new Dictionary<(int, int), ResourceField>();
        foreach (ResourceField field in sim.Fields)
        {
            for (int x = field.MapX; x < field.MapX + field.Size; x++)
            {
                for (int z = field.MapZ; z < field.MapZ + field.Size; z++)
                {
                    fieldCells[(x, z)] = field;
                }
            }
        }
        Assert.NotEmpty(fieldCells);
        // The starter fields hold their own kind and amount whatever the biome.
        var starters = new HashSet<(int, int)>(new WorldGenerator(seed, PlanetDefs.Starter).StarterFields.Select(f => (f.MapX, f.MapZ)));
        Assert.NotEmpty(starters);
        foreach (ResourceField field in sim.Fields)
        {
            for (int x = field.MapX; x < field.MapX + field.Size; x++)
            {
                for (int z = field.MapZ; z < field.MapZ + field.Size; z++)
                {
                    Assert.Equal(MapFeature.None, sim.MapFeatureAt(x, z));
                    Assert.True(TerrainDefs.For(sim.MapTerrainAt(x, z)).Walkable);
                    BiomeType biome = sim.MapBiomeAt(x, z);
                    if (field.Motherlode is MotherlodeType kind)
                    {
                        Assert.Contains(biome, MotherlodeDefs.For(kind).Biomes);
                    }
                    else if (starters.Contains((field.MapX, field.MapZ)))
                    {
                        Assert.Equal(WorldGenerator.StarterFieldAmount, field.InitialAmount);
                    }
                    else
                    {
                        Assert.True(BiomeDefs.For(biome).FieldWeights.ContainsKey(field.Type), $"{field.Type} in {biome}");
                        Assert.Equal(BiomeDefs.For(biome).FieldAmount(field.Type), field.InitialAmount);
                    }
                }
            }
            for (int x = field.MapX - 1; x <= field.MapX + field.Size; x++)
            {
                for (int z = field.MapZ - 1; z <= field.MapZ + field.Size; z++)
                {
                    if (fieldCells.TryGetValue((x, z), out ResourceField? other))
                    {
                        Assert.Same(field, other);
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    public void TheStarterSet_LiesInTheRing_OnOpenCells_TouchingNoOtherField(int seed)
    {
        Simulation sim = Generated(seed);
        WorldGenerator generator = sim.Generator!;
        (int sx, int sz) = generator.SpawnCell;

        Assert.Equal(new[] { ResourceType.Wood, ResourceType.Wood, ResourceType.Stone }, generator.StarterFields.Select(f => f.Type));
        foreach ((ResourceType type, int x, int z) in generator.StarterFields)
        {
            ResourceField? field = sim.FieldAt(x * Simulation.FineCellsPerMapCell, z * Simulation.FineCellsPerMapCell);
            Assert.NotNull(field);
            Assert.Equal(type, field.Type);
            Assert.Equal(WorldGenerator.StarterFieldAmount, field.InitialAmount);
            float distance = MathF.Sqrt((x - sx) * (x - sx) + (z - sz) * (z - sz));
            Assert.InRange(distance, WorldGenerator.StarterRingMin, WorldGenerator.StarterRingMax);
            Assert.Equal(MapFeature.None, sim.MapFeatureAt(x, z));
            Assert.True(TerrainDefs.For(sim.MapTerrainAt(x, z)).Walkable);
            Assert.DoesNotContain(sim.Fields, other => other != field && Math.Abs(other.MapX - x) <= 1 && Math.Abs(other.MapZ - z) <= 1);
        }
    }

    [Fact]
    public void TheNewDeposits_GenerateInTheirBiomes()
    {
        var found = new HashSet<ResourceType>();
        for (int seed = 1; seed <= 6 && found.Count < 9; seed++)
        {
            Simulation sim = Generated(seed);
            for (int cx = -2; cx <= 2; cx++)
            {
                for (int cz = -2; cz <= 2; cz++)
                {
                    sim.MapTerrainAt(Chunk.Origin(cx), Chunk.Origin(cz));
                }
            }
            foreach (ResourceField field in sim.Fields)
            {
                found.Add(field.Type);
            }
        }
        ResourceType[] newer =
        {
            ResourceType.Bauxite, ResourceType.Quartz, ResourceType.Limestone, ResourceType.Sulfur,
            ResourceType.TitaniumOre, ResourceType.RareEarths, ResourceType.UraniumOre, ResourceType.Crystals,
            ResourceType.Sand
        };
        Assert.All(newer, type => Assert.Contains(type, found));
    }

    [Fact]
    public void Motherlodes_AreRare_FarFromTheSpawn_AndOneAChunkAtMost()
    {
        int chunks = 0;
        int lodes = 0;
        for (int seed = 1; seed <= 8; seed++)
        {
            Simulation sim = Generated(seed);
            (int sx, int sz) = sim.Generator!.SpawnCell;
            for (int cx = Chunk.Of(sx) - 2; cx <= Chunk.Of(sx) + 2; cx++)
            {
                for (int cz = Chunk.Of(sz) - 2; cz <= Chunk.Of(sz) + 2; cz++)
                {
                    sim.MapTerrainAt(Chunk.Origin(cx), Chunk.Origin(cz));
                    chunks++;
                }
            }
            var perChunk = new HashSet<(int, int)>();
            foreach (ResourceField lode in sim.Fields.Where(f => f.IsMotherlode))
            {
                lodes++;
                Assert.Equal(2, lode.Size);
                float dx = lode.MapX + 1 - sx;
                float dz = lode.MapZ + 1 - sz;
                Assert.True(dx * dx + dz * dz >= WorldGenerator.MotherlodeSpawnDistance * WorldGenerator.MotherlodeSpawnDistance);
                Assert.True(perChunk.Add((Chunk.Of(lode.MapX), Chunk.Of(lode.MapZ))), "two motherlodes in one chunk");
                Assert.True(sim.IsDiscovered(lode.Type) || !sim.IsExplored(lode.MapX, lode.MapZ));
            }
        }
        // A 1 in 5 chance a chunk, less where no biome hosts one.
        Assert.InRange(lodes, 1, chunks / 4);
    }

    [Theory]
    [InlineData("Starter")]
    [InlineData("Barren")]
    [InlineData("Ice")]
    public void BiomeMix_FollowsThePlanetWeights_OnAverage(string planetName)
    {
        PlanetDef planet = PlanetDefs.Named(planetName);
        Assert.Equal(planetName, planet.Name);
        var counts = new Dictionary<BiomeType, double>();
        double total = 0;
        for (int seed = 1; seed <= 10; seed++)
        {
            var generator = new WorldGenerator(seed, planet);
            // Every 4th cell of a 6 x 6 chunk area is plenty to measure shares.
            for (int x = -3 * Chunk.Size; x < 3 * Chunk.Size; x += 4)
            {
                for (int z = -3 * Chunk.Size; z < 3 * Chunk.Size; z += 4)
                {
                    BiomeType biome = generator.BiomeAt(x, z);
                    counts.TryGetValue(biome, out double c);
                    counts[biome] = c + 1;
                    total++;
                }
            }
        }
        foreach (BiomeType biome in Enum.GetValues<BiomeType>())
        {
            counts.TryGetValue(biome, out double c);
            double share = 100.0 * c / total;
            double want = 100.0 * planet.Share(biome);
            // Within 4 points, or a fifth of a large share: a 40% biome swings more than a 6% one, and
            // the sample sits around the spawn, which is never in the sea, so Ocean reads a little low.
            Assert.True(Math.Abs(share - want) <= Math.Max(4.0, want * 0.2), $"{biome}: {share:F1}% vs {want:F1}%");
        }
    }

    [Fact]
    public void Chunks_GenerateAroundThePlayer_AndOnDemand()
    {
        Simulation sim = Generated(9);
        Assert.Equal(9, sim.ChunkCount);
        Assert.False(sim.IsChunkGenerated(3, 0));

        sim.Debug.TeleportPlayer(Chunk.Size * 3 * Simulation.FineCellsPerMapCell + 10f, 10f);
        sim.Step(SimTestHelpers.TickSeconds);
        for (int cx = 2; cx <= 4; cx++)
        {
            for (int cz = -1; cz <= 1; cz++)
            {
                Assert.True(sim.IsChunkGenerated(cx, cz), $"chunk ({cx}, {cz})");
            }
        }

        // Reading a far cell generates its chunk.
        _ = sim.MapTerrainAt(-1000, 500);
        Assert.True(sim.IsChunkGenerated(Chunk.Of(-1000), Chunk.Of(500)));
        Assert.True(sim.MapInBounds(-1000, 500));
    }

    [Fact]
    public void GeneratedWorld_HasNoEdge_AndBoundedWorldsKeepTheirs()
    {
        Simulation generated = Generated(1);
        Assert.True(generated.InBounds(-5000, 7000));
        Assert.Throws<InvalidOperationException>(() => generated.MapWidth);

        var testMap = new Simulation();
        Assert.False(testMap.InBounds(-1, 0));
        Assert.Equal(16, testMap.MapWidth);
        Assert.Equal(1, testMap.ChunkCount);
        Assert.Equal(WorldKind.TestMap, testMap.World.Kind);
    }

    [Fact]
    public void ResetToGeneratedWorld_SwitchesKindsBothWays()
    {
        var sim = new Simulation();
        sim.Debug.ResetToGeneratedWorld(5);
        Assert.Equal(WorldKind.Generated, sim.World.Kind);
        Assert.Equal(5, sim.World.Seed);
        Assert.Equal(sim.Generator!.SpawnPoint, sim.Player.Position);

        sim.Debug.ResetToEmptyMap();
        Assert.Equal(WorldKind.Empty, sim.World.Kind);
        Assert.Empty(sim.Fields);
        Assert.Equal(new Vector3(32f, 0f, 32f), sim.Player.Position);
    }

    private static void AssertOpenClearing(WorldGenerator generator, int sx, int sz)
    {
        var chunks = new Dictionary<(int, int), GeneratedChunk>();
        GeneratedChunk ChunkFor(int x, int z)
        {
            (int, int) key = (Chunk.Of(x), Chunk.Of(z));
            if (!chunks.TryGetValue(key, out GeneratedChunk? g))
            {
                g = generator.Generate(key.Item1, key.Item2);
                chunks[key] = g;
            }
            return g;
        }

        int r = WorldGenerator.SpawnClearRadius;
        for (int x = sx - r; x <= sx + r; x++)
        {
            for (int z = sz - r; z <= sz + r; z++)
            {
                if ((x - sx) * (x - sx) + (z - sz) * (z - sz) > r * r)
                {
                    continue;
                }
                Chunk chunk = ChunkFor(x, z).Chunk;
                int lx = x - Chunk.Origin(chunk.ChunkX);
                int lz = z - Chunk.Origin(chunk.ChunkZ);
                // The ground of its own region (the spawn's buildable), with no patches.
                BiomeType biome = chunk.BiomeAt(lx, lz);
                if (x == sx && z == sz)
                {
                    Assert.True(TerrainDefs.For(BiomeDefs.For(biome).BaseTerrain).Buildable, $"spawn on {biome}");
                }
                Assert.Equal(BiomeDefs.For(biome).BaseTerrain, chunk.TerrainAt(lx, lz));
                Assert.Equal(MapFeature.None, chunk.FeatureAt(lx, lz));
            }
        }
        foreach (GeneratedChunk g in chunks.Values)
        {
            foreach ((ResourceType _, int fx, int fz) in g.Fields)
            {
                Assert.False(Math.Abs(fx - sx) <= WorldGenerator.SpawnFieldGap && Math.Abs(fz - sz) <= WorldGenerator.SpawnFieldGap, "field at the spawn");
            }
        }
    }

    private static string Snapshot(GeneratedChunk g)
    {
        var text = new System.Text.StringBuilder();
        for (int x = 0; x < Chunk.Size; x++)
        {
            for (int z = 0; z < Chunk.Size; z++)
            {
                text.Append((int)g.Chunk.BiomeAt(x, z)).Append((int)g.Chunk.TerrainAt(x, z)).Append((int)g.Chunk.FeatureAt(x, z))
                    .Append(g.Chunk.RiverFlowAt(x, z)?.ToString() ?? "-");
            }
        }
        foreach ((ResourceType type, int fx, int fz) in g.Fields)
        {
            text.Append(type).Append(fx).Append(',').Append(fz).Append(';');
        }
        return text.ToString();
    }

    private static void AssertSame(GeneratedChunk a, GeneratedChunk b)
    {
        Assert.Equal(Snapshot(a), Snapshot(b));
    }
}
