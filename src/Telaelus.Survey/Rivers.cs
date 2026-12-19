using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Survey;

/// <summary>
/// River measures over a grid of chunks around each world's spawn: rivers as the game joins them
/// (across edges) and as the eye joins them (across corners too), their sizes, their share of the
/// land, where they end, and how long chunk generation takes.
/// </summary>
public static class Rivers
{
    private static readonly (int X, int Z)[] Edges = { (1, 0), (-1, 0), (0, 1), (0, -1) };
    private static readonly (int X, int Z)[] Around = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) };

    public static void Print(IReadOnlyList<int> seeds, int radius)
    {
        var sizes = new List<int>();
        var spans = new List<int>();
        int cornerJoined = 0;
        long riverCells = 0;
        long landCells = 0;
        int intoWater = 0;
        int dryEnds = 0;
        int joins = 0;
        int straight = 0;
        double generateMs = 0;
        int chunks = 0;
        foreach (int seed in seeds)
        {
            var watch = Stopwatch.StartNew();
            var generator = new WorldGenerator(seed, PlanetDefs.Starter);
            double spawnMs = watch.Elapsed.TotalMilliseconds;
            int scx = Chunk.Of(generator.SpawnCell.X);
            int scz = Chunk.Of(generator.SpawnCell.Z);
            int side = (2 * radius + 1) * Chunk.Size;
            int ox = (scx - radius) * Chunk.Size;
            int oz = (scz - radius) * Chunk.Size;
            var terrain = new TerrainType[side, side];
            var river = new bool[side, side];
            var flow = new Facing?[side, side];
            watch.Restart();
            for (int cx = scx - radius; cx <= scx + radius; cx++)
            {
                for (int cz = scz - radius; cz <= scz + radius; cz++)
                {
                    Chunk chunk = generator.Generate(cx, cz).Chunk;
                    chunks++;
                    for (int i = 0; i < Chunk.Size; i++)
                    {
                        for (int j = 0; j < Chunk.Size; j++)
                        {
                            int x = cx * Chunk.Size + i - ox;
                            int z = cz * Chunk.Size + j - oz;
                            terrain[x, z] = chunk.TerrainAt(i, j);
                            river[x, z] = chunk.FeatureAt(i, j) == MapFeature.River;
                            flow[x, z] = chunk.RiverFlowAt(i, j);
                        }
                    }
                }
            }
            generateMs += watch.Elapsed.TotalMilliseconds;

            bool In(int x, int z) => x >= 0 && z >= 0 && x < side && z < side;
            var inflows = new int[side, side];
            for (int x = 0; x < side; x++)
            {
                for (int z = 0; z < side; z++)
                {
                    if (!TerrainDefs.IsWater(terrain[x, z]))
                    {
                        landCells++;
                    }
                    if (!river[x, z] || flow[x, z] is not Facing edge)
                    {
                        continue;
                    }
                    riverCells++;
                    (int dx, int dz) = Simulation.EdgeOffset(edge);
                    int nx = x + dx;
                    int nz = z + dz;
                    if (!In(nx, nz))
                    {
                        continue;
                    }
                    if (river[nx, nz])
                    {
                        inflows[nx, nz]++;
                    }
                    else if (TerrainDefs.IsWater(terrain[nx, nz]))
                    {
                        intoWater++;
                    }
                    else
                    {
                        dryEnds++;
                    }
                }
            }
            for (int x = 0; x < side; x++)
            {
                for (int z = 0; z < side; z++)
                {
                    if (inflows[x, z] >= 2)
                    {
                        joins++;
                    }
                    if (river[x, z] && inflows[x, z] == 1 && flow[x, z] is Facing outEdge)
                    {
                        // Straight: its one inflow comes from the far side of where it flows out.
                        (int dx, int dz) = Simulation.EdgeOffset(outEdge);
                        int ux = x - dx;
                        int uz = z - dz;
                        if (In(ux, uz) && river[ux, uz] && flow[ux, uz] == outEdge)
                        {
                            straight++;
                        }
                    }
                }
            }

            foreach ((int size, int span) in Components(river, side, Edges))
            {
                sizes.Add(size);
                spans.Add(span);
            }
            cornerJoined += Components(river, side, Around).Count;
            Console.WriteLine($"seed {seed}: spawn search {spawnMs:0} ms ({generator.SpawnAttemptsUsed} tries)");
        }

        sizes.Sort();
        spans.Sort();
        Console.WriteLine();
        Console.WriteLine($"Rivers over {seeds.Count} worlds, {2 * radius + 1} x {2 * radius + 1} chunks around each spawn:");
        Console.WriteLine($"  rivers (joined across edges): {sizes.Count}; joined across corners too: {cornerJoined}");
        if (sizes.Count > 0)
        {
            Console.WriteLine($"  cells per river: median {P(sizes, 0.5)}, p75 {P(sizes, 0.75)}, p90 {P(sizes, 0.9)}, longest {sizes[^1]}");
            Console.WriteLine($"  span (longest bounding-box side): median {P(spans, 0.5)}, p75 {P(spans, 0.75)}, p90 {P(spans, 0.9)}, longest {spans[^1]}");
            Console.WriteLine($"  spanning 64 or more: {spans.Count(s => s >= 64)}; 128 or more: {spans.Count(s => s >= 128)}");
        }
        string share = landCells == 0 ? "0" : (100.0 * riverCells / landCells).ToString("0.00", CultureInfo.InvariantCulture);
        Console.WriteLine($"  river cells: {riverCells} ({share}% of land)");
        Console.WriteLine($"  ends: {intoWater} into water, {dryEnds} on dry land; joins: {joins}");
        string straightShare = riverCells == 0 ? "0" : (100.0 * straight / riverCells).ToString("0", CultureInfo.InvariantCulture);
        Console.WriteLine($"  straight cells (a bridge can cross): {straight} ({straightShare}%)");
        Console.WriteLine($"  chunk generation: {generateMs / Math.Max(1, chunks):0.0} ms a chunk ({chunks} chunks)");
    }

    private static int P(List<int> sorted, double p)
    {
        return sorted[(int)(p * (sorted.Count - 1))];
    }

    /// <summary>Each joined group of river cells: its cell count and its longest bounding-box side.</summary>
    private static List<(int Size, int Span)> Components(bool[,] river, int side, (int X, int Z)[] steps)
    {
        var result = new List<(int, int)>();
        var seen = new bool[side, side];
        var queue = new Queue<(int X, int Z)>();
        for (int x = 0; x < side; x++)
        {
            for (int z = 0; z < side; z++)
            {
                if (!river[x, z] || seen[x, z])
                {
                    continue;
                }
                seen[x, z] = true;
                queue.Enqueue((x, z));
                int size = 0;
                int minX = x;
                int maxX = x;
                int minZ = z;
                int maxZ = z;
                while (queue.Count > 0)
                {
                    (int a, int b) = queue.Dequeue();
                    size++;
                    minX = Math.Min(minX, a);
                    maxX = Math.Max(maxX, a);
                    minZ = Math.Min(minZ, b);
                    maxZ = Math.Max(maxZ, b);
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
                result.Add((size, Math.Max(maxX - minX, maxZ - minZ) + 1));
            }
        }
        return result;
    }
}
