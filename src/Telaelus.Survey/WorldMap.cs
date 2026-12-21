using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Imaging;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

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

    private static readonly (byte R, byte G, byte B) BuildingColor = (90, 90, 90);
    private static readonly (byte R, byte G, byte B) OutpostColor = (255, 140, 0);
    private static readonly (byte R, byte G, byte B) OfflineColor = (220, 0, 0);
    private static readonly (byte R, byte G, byte B) RelayColor = (0, 60, 255);

    /// <summary>
    /// Draws the grid of chunks within <paramref name="radius"/> of the spawn chunk and writes it to
    /// <paramref name="path"/>; with a save, its fog, buildings, player, and trail go over the terrain.
    /// </summary>
    public static void Draw(int seed, WorldGenerator generator, int radius, IReadOnlyList<ResourceType> fields, string path, SaveView? save = null)
    {
        Simulation? sim = save?.Sim;
        bool fog = sim is not null && sim.World.Fog;
        int spawnChunkX = Chunk.Of(generator.SpawnCell.X);
        int spawnChunkZ = Chunk.Of(generator.SpawnCell.Z);
        int minX = Chunk.Origin(spawnChunkX - radius);
        int minZ = Chunk.Origin(spawnChunkZ - radius);
        int side = (2 * radius + 1) * Chunk.Size * CellPixels;
        int legendLines = 2 + (fields.Count + 3) / 4 + (sim is null ? 0 : 2);
        var png = new Png(Math.Max(side, 720), side + 14 + legendLines * 16, (255, 255, 255));

        var found = new List<(ResourceType Type, int X, int Z)>();
        int exploredInGrid = 0;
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
                            color = Shade(color, 0.8);
                        }
                        if (fog && !sim!.IsExplored(originX + x, originZ + z))
                        {
                            color = Shade(color, 0.5);
                        }
                        else if (fog)
                        {
                            exploredInGrid++;
                        }
                        png.Fill((originX + x - minX) * CellPixels, (originZ + z - minZ) * CellPixels, CellPixels, CellPixels, color);
                    }
                }
                found.AddRange(generated.Fields.Concat(generated.StarterFields).Where(f => fields.Contains(f.Type)));
            }
        }

        if (save?.Trail is { Count: > 1 } trail)
        {
            for (int i = 1; i < trail.Count; i++)
            {
                double share = (double)i / (trail.Count - 1);
                (byte R, byte G, byte B) color = ((byte)(255 * share), 0, (byte)(255 * (1 - share)));
                Line(png, Pixel(trail[i - 1].X, minX), Pixel(trail[i - 1].Z, minZ), Pixel(trail[i].X, minX), Pixel(trail[i].Z, minZ), color);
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
        if (sim is not null)
        {
            foreach (Building building in sim.Buildings)
            {
                int bx = Pixel(building.Position.X / Simulation.FineCellsPerMapCell, minX);
                int bz = Pixel(building.Position.Z / Simulation.FineCellsPerMapCell, minZ);
                switch (building.Type)
                {
                    case BuildingType.Hq:
                        break;
                    case BuildingType.Outpost:
                        png.Fill(bx - 5, bz - 5, 10, 10, Ink);
                        png.Fill(bx - 4, bz - 4, 8, 8, building.Online ? OutpostColor : OfflineColor);
                        break;
                    case BuildingType.Relay:
                        Diamond(png, bx, bz, 5, RelayColor);
                        break;
                    default:
                        png.Fill(bx - 2, bz - 2, 4, 4, BuildingColor);
                        break;
                }
            }
        }
        png.Disc((generator.SpawnCell.X - minX) * CellPixels + 1, (generator.SpawnCell.Z - minZ) * CellPixels + 1, 6, (255, 255, 255), Ink);
        if (sim is not null)
        {
            int px = Pixel(sim.Player.Position.X / Simulation.FineCellsPerMapCell, minX);
            int pz = Pixel(sim.Player.Position.Z / Simulation.FineCellsPerMapCell, minZ);
            png.Fill(px - 6, pz - 1, 13, 3, Ink);
            png.Fill(px - 1, pz - 6, 3, 13, Ink);
        }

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
            string explored = fog ? $", {found.Count(f => f.Type == fields[i] && sim!.IsExplored(f.X, f.Z))} explored" : "";
            lx = Swatch(png, lx, y, FieldColors[i % FieldColors.Length], $"{ResourceDefs.For(fields[i]).Name} ({count}{explored})");
        }
        if (fields.Count > 0)
        {
            y += 16;
        }
        if (sim is not null)
        {
            lx = Swatch(png, 6, y, OutpostColor, "Outpost");
            lx = Swatch(png, lx, y, OfflineColor, "Offline outpost");
            lx = Swatch(png, lx, y, RelayColor, "Relay");
            lx = Swatch(png, lx, y, BuildingColor, "Building");
            png.Text(lx, y, "+ = player" + (save!.Trail is { Count: > 1 } ? "  trail blue to red" : ""), Ink);
            y += 16;
        }
        png.Text(6, y, $"Seed {seed}  radius {radius} ({2 * radius + 1} x {2 * radius + 1} chunks of {Chunk.Size} cells)  circle = spawn", Ink);
        if (sim is not null)
        {
            y += 16;
            string caption = $"{Hours(save!.PlaySeconds)} played  {sim.Buildings.Count} buildings";
            if (fog)
            {
                caption += $"  {sim.ExploredCount} explored";
                int outside = sim.ExploredCount - exploredInGrid;
                if (outside > 0)
                {
                    caption += $" ({outside} outside the map)";
                }
            }
            png.Text(6, y, caption, Ink);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        png.Save(path);
    }

    private static string Hours(double seconds)
    {
        return $"{(int)(seconds / 3600)}h {(int)(seconds % 3600 / 60):00}m";
    }

    private static int Pixel(double mapCell, int min)
    {
        return (int)Math.Round((mapCell - min) * CellPixels);
    }

    private static (byte R, byte G, byte B) Shade((byte R, byte G, byte B) color, double by)
    {
        return ((byte)(color.R * by), (byte)(color.G * by), (byte)(color.B * by));
    }

    private static void Diamond(Png png, int cx, int cy, int radius, (byte R, byte G, byte B) color)
    {
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                int d = Math.Abs(dx) + Math.Abs(dy);
                if (d <= radius)
                {
                    png.Set(cx + dx, cy + dy, d == radius ? Ink : color);
                }
            }
        }
    }

    /// <summary>A line two pixels wide.</summary>
    private static void Line(Png png, int x0, int y0, int x1, int y1, (byte R, byte G, byte B) color)
    {
        int steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
        for (int i = 0; i <= steps; i++)
        {
            double share = steps == 0 ? 0 : (double)i / steps;
            png.Fill((int)Math.Round(x0 + (x1 - x0) * share), (int)Math.Round(y0 + (y1 - y0) * share), 2, 2, color);
        }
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

/// <summary>A save drawn over the map: its sim, its play time, and a bot run's trail in map cells, oldest first.</summary>
public sealed record SaveView(Simulation Sim, double PlaySeconds, IReadOnlyList<(double X, double Z)>? Trail);
