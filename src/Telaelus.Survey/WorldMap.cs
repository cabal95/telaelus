using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Sim;

namespace Telaelus.Survey;

/// <summary>
/// Draws the survey's chunk grid as a PNG: terrain at 2 pixels a map cell, faint chunk lines, the
/// spawn (where a new game's HQ stands), the fields of the deposits asked for, and a legend.
/// </summary>
public static class WorldMap
{
    private const int CellPixels = 2;

    private static readonly (byte R, byte G, byte B) Ink = (20, 20, 20);

    private static readonly Dictionary<TerrainType, (byte R, byte G, byte B)> TerrainColors = new()
    {
        [TerrainType.Grass] = (120, 170, 90),
        [TerrainType.Sand] = (222, 200, 140),
        [TerrainType.Snow] = (235, 240, 245),
        [TerrainType.Rock] = (130, 125, 120),
        [TerrainType.Mud] = (110, 90, 60),
        [TerrainType.ShallowWater] = (110, 170, 220),
        [TerrainType.DeepWater] = (40, 80, 160),
        [TerrainType.Lava] = (200, 60, 20),
        [TerrainType.SaltFlat] = (230, 225, 210)
    };

    // One color per listed deposit, in the order listed; none near a terrain color (lava is red).
    private static readonly (byte R, byte G, byte B)[] FieldColors =
    {
        (255, 0, 255),
        (250, 220, 0),
        (0, 220, 220),
        (255, 130, 0),
        (255, 255, 255),
        (0, 0, 0),
        (120, 0, 200),
        (255, 150, 200)
    };

    /// <summary>Draws the grid of chunks within <paramref name="radius"/> of the spawn chunk and writes it to <paramref name="path"/>.</summary>
    public static void Draw(int seed, WorldGenerator generator, int radius, IReadOnlyList<ResourceType> fields, string path)
    {
        int spawnChunkX = Chunk.Of(generator.SpawnCell.X);
        int spawnChunkZ = Chunk.Of(generator.SpawnCell.Z);
        int minX = Chunk.Origin(spawnChunkX - radius);
        int minZ = Chunk.Origin(spawnChunkZ - radius);
        int side = (2 * radius + 1) * Chunk.Size * CellPixels;
        int legendLines = 2 + (fields.Count + 3) / 4;
        var png = new Png(Math.Max(side, 720), side + 14 + legendLines * 16, (255, 255, 255));

        var found = new List<(ResourceType Type, int X, int Z)>();
        for (int dz = -radius; dz <= radius; dz++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                GeneratedChunk generated = generator.Generate(spawnChunkX + dx, spawnChunkZ + dz);
                Chunk chunk = generated.Chunk;
                int originX = Chunk.Origin(chunk.ChunkX);
                int originZ = Chunk.Origin(chunk.ChunkZ);
                for (int z = 0; z < Chunk.Size; z++)
                {
                    for (int x = 0; x < Chunk.Size; x++)
                    {
                        (byte R, byte G, byte B) color = TerrainColors[chunk.TerrainAt(x, z)];
                        // A faint line along each chunk's top and left edge.
                        if (x == 0 || z == 0)
                        {
                            color = ((byte)(color.R * 0.8), (byte)(color.G * 0.8), (byte)(color.B * 0.8));
                        }
                        png.Fill((originX + x - minX) * CellPixels, (originZ + z - minZ) * CellPixels, CellPixels, CellPixels, color);
                    }
                }
                found.AddRange(generated.Fields.Concat(generated.StarterFields).Where(f => fields.Contains(f.Type)));
            }
        }

        foreach ((ResourceType type, int x, int z) in found)
        {
            (byte R, byte G, byte B) color = FieldColors[IndexOf(fields, type) % FieldColors.Length];
            int px = (x - minX) * CellPixels;
            int pz = (z - minZ) * CellPixels;
            png.Fill(px - 2, pz - 2, 6, 6, Ink);
            png.Fill(px - 1, pz - 1, 4, 4, color);
        }
        png.Disc((generator.SpawnCell.X - minX) * CellPixels + 1, (generator.SpawnCell.Z - minZ) * CellPixels + 1, 6, (255, 255, 255), Ink);

        int y = side + 8;
        int lx = 6;
        foreach ((TerrainType type, (byte R, byte G, byte B) color) in TerrainColors)
        {
            lx = Swatch(png, lx, y, color, TerrainName(type));
        }
        y += 16;
        lx = 6;
        for (int i = 0; i < fields.Count; i++)
        {
            if (i > 0 && i % 4 == 0)
            {
                y += 16;
                lx = 6;
            }
            int count = found.Count(f => f.Type == fields[i]);
            lx = Swatch(png, lx, y, FieldColors[i % FieldColors.Length], $"{ResourceDefs.For(fields[i]).Name} ({count})");
        }
        if (fields.Count > 0)
        {
            y += 16;
        }
        png.Text(6, y, $"Seed {seed}  radius {radius} ({2 * radius + 1} x {2 * radius + 1} chunks of {Chunk.Size} cells)  circle = spawn", Ink);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        png.Save(path);
    }

    private static int Swatch(Png png, int x, int y, (byte R, byte G, byte B) color, string name)
    {
        png.Fill(x, y, 10, 10, Ink);
        png.Fill(x + 1, y + 1, 8, 8, color);
        return png.Text(x + 14, y, name, Ink) + 12;
    }

    private static int IndexOf(IReadOnlyList<ResourceType> fields, ResourceType type)
    {
        for (int i = 0; i < fields.Count; i++)
        {
            if (fields[i] == type)
            {
                return i;
            }
        }
        return -1;
    }

    private static string TerrainName(TerrainType type)
    {
        return type switch
        {
            TerrainType.ShallowWater => "Shallow",
            TerrainType.DeepWater => "Deep water",
            TerrainType.SaltFlat => "Salt flat",
            _ => type.ToString()
        };
    }
}
