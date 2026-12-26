using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;

namespace Telaelus.Survey;

/// <summary>
/// Prints what world generation puts in a grid of chunks centered on the spawn chunk: each
/// chunk's biome mix, its fields by type, and its motherlode, then the grid's totals. The world
/// comes from a seed or from a save's start planet, and is generated exactly as the game generates
/// it. Or, for a server seed, lists its solar systems (<see cref="Systems"/>).
/// </summary>
public static class Program
{
    private const string Usage =
        "Usage: dotnet run --project src/Telaelus.Survey -- (--seed <n> | --save <name or path>) [--radius <r>] [--planet <name>]\n"
        + "  --seed    a world seed (a server seed with --systems and --system)\n"
        + "  --save    a save name in the game's saves folder (\"Save 1\") or a path to a .save file\n"
        + "  --planet  with --seed, the planet: Starter (the default), Barren, or Ice\n"
        + "  --radius  chunks from the spawn chunk on each side (default 2, a 5 x 5 grid)\n"
        + "  --find    a resource (\"Quartz\", \"Iron Ore\", \"IronOre\"); lists every field of it in the grid,\n"
        + "            nearest the spawn first, plus motherlodes that yield it. Repeat for more resources.\n"
        + "  --rivers  river measures instead: sizes, share of land, ends, and generation time\n"
        + "  --seeds   with --rivers, a range of world seeds (\"1-8\", the default)\n"
        + "  --map     draw the grid as a PNG instead: terrain, chunk lines, and the spawn (the HQ);\n"
        + "            --radius 0 draws only the spawn chunk\n"
        + "            with --map and --save, the save's fog, buildings, and player are drawn too\n"
        + "  --fields  with --map, deposits whose fields are marked, comma-separated (\"Crude Oil,Sand\")\n"
        + "  --out     with --map, the PNG to write (default test-output/maps/<timestamp>-seed<n>.png)\n"
        + "  --trail   with --map and --save, a bot run's <world>-<bot>.snapshots.jsonl: the player's path\n"
        + "  --systems list a server seed's solar systems instead: id, name, planets (* the default start), and fields\n"
        + "  --ids     with --systems, the system ids (\"0-19\", the default)\n"
        + "  --system  one solar system in full, by id or name (\"Amber Reach\"), with each landable planet's world seed";

    public static int Main(string[] args)
    {
        int? seed = null;
        string? save = null;
        int radius = 2;
        PlanetDef planet = PlanetDefs.Starter;
        var finds = new List<ResourceType>();
        bool rivers = false;
        IReadOnlyList<int> seeds = Enumerable.Range(1, 8).ToList();
        int? riverRadius = null;
        bool map = false;
        var mapFields = new List<ResourceType>();
        string? mapOut = null;
        string? trail = null;
        SaveFile? loaded = null;
        bool systems = false;
        (int First, int Last) ids = (0, 19);
        string? system = null;
        for (int i = 0; i < args.Length; i++)
        {
            string value = i + 1 < args.Length ? args[i + 1] : "";
            switch (args[i])
            {
                case "--seed":
                    seed = int.Parse(value);
                    i++;
                    break;
                case "--save":
                    save = value;
                    i++;
                    break;
                case "--planet":
                    if (PlanetDefs.Find(value) is not PlanetDef named)
                    {
                        Console.Error.WriteLine($"Unknown planet \"{value}\": Starter, Barren, or Ice.");
                        return 2;
                    }
                    planet = named;
                    i++;
                    break;
                case "--radius":
                    radius = int.Parse(value);
                    riverRadius = radius;
                    i++;
                    break;
                case "--rivers":
                    rivers = true;
                    break;
                case "--systems":
                    systems = true;
                    break;
                case "--ids":
                    string[] range = value.Split('-');
                    ids = (int.Parse(range[0]), int.Parse(range[^1]));
                    i++;
                    break;
                case "--system":
                    system = value;
                    i++;
                    break;
                case "--map":
                    map = true;
                    break;
                case "--trail":
                    trail = value;
                    i++;
                    break;
                case "--out":
                    mapOut = value;
                    i++;
                    break;
                case "--fields":
                    foreach (string name in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (ParseResource(name) is not ResourceType field || !ResourceDefs.For(field).HasFields)
                        {
                            Console.Error.WriteLine($"Unknown deposit \"{name}\". Deposits: "
                                + string.Join(", ", Enum.GetValues<ResourceType>().Where(t => ResourceDefs.For(t).HasFields).Select(ResourceName)));
                            return 2;
                        }
                        mapFields.Add(field);
                    }
                    i++;
                    break;
                case "--seeds":
                    string[] ends = value.Split('-');
                    int first = int.Parse(ends[0]);
                    int last = ends.Length > 1 ? int.Parse(ends[1]) : first;
                    seeds = Enumerable.Range(first, last - first + 1).ToList();
                    i++;
                    break;
                case "--find":
                    if (ParseResource(value) is not ResourceType found)
                    {
                        Console.Error.WriteLine($"Unknown resource \"{value}\". Resources: "
                            + string.Join(", ", Enum.GetValues<ResourceType>().Select(ResourceName)));
                        return 2;
                    }
                    finds.Add(found);
                    i++;
                    break;
                default:
                    Console.Error.WriteLine(Usage);
                    return 2;
            }
        }

        if (rivers)
        {
            Rivers.Print(seed is int one ? new[] { one } : seeds, riverRadius ?? 5);
            return 0;
        }

        if (systems || system is not null)
        {
            if (seed is not int serverSeed)
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }
            return system is not null ? Systems.PrintOne(serverSeed, system) : Systems.PrintList(serverSeed, ids.First, ids.Last);
        }

        if (save is not null)
        {
            string path = ResolveSave(save);
            SaveFile file = SaveFormat.Read(File.ReadAllBytes(path));
            if (file.Sim.World.Kind != WorldKind.Generated)
            {
                Console.Error.WriteLine($"{path} is not a generated world ({file.Sim.World.Kind}).");
                return 1;
            }
            seed = file.Sim.World.Seed;
            planet = PlanetDefs.Named(file.Sim.World.Planet);
            loaded = file;
            Console.WriteLine($"Save: {path}");
        }
        if (seed is not int worldSeed)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        var generator = new WorldGenerator(worldSeed, planet);
        if (map)
        {
            string path = mapOut ?? Path.Combine("test-output", "maps", $"{DateTime.Now:yyyyMMdd-HHmmss}-seed{worldSeed}.png");
            if (!Path.IsPathRooted(path))
            {
                path = Path.Combine(RepoRoot(), path);
            }
            SaveView? view = null;
            if (loaded is not null)
            {
                IReadOnlyList<(double X, double Z)>? points = null;
                if (trail is not null)
                {
                    if (Trail.Read(trail, worldSeed, out string? problem) is not { } read)
                    {
                        Console.Error.WriteLine(problem);
                        return 1;
                    }
                    points = read;
                }
                view = new SaveView(Simulation.FromSave(loaded.Sim), loaded.Header.PlayTimeSeconds, points);
            }
            else if (trail is not null)
            {
                Console.Error.WriteLine("--trail needs --save: the save of the run the trail is from.");
                return 2;
            }
            WorldMap.Draw(worldSeed, generator, radius, mapFields, path, view);
            Console.WriteLine(path);
            return 0;
        }
        int spawnChunkX = Chunk.Of(generator.SpawnCell.X);
        int spawnChunkZ = Chunk.Of(generator.SpawnCell.Z);
        int side = 2 * radius + 1;
        Console.WriteLine($"Seed: {worldSeed}   Planet: {generator.Planet.Name}");
        Console.WriteLine($"Spawn: map cell ({generator.SpawnCell.X}, {generator.SpawnCell.Z}) in chunk ({spawnChunkX}, {spawnChunkZ})");
        Console.WriteLine($"Grid: {side} x {side} chunks of {Chunk.Size} x {Chunk.Size} map cells");
        Console.WriteLine();

        var totalFields = new Dictionary<ResourceType, int>();
        var totalBiomes = new Dictionary<BiomeType, int>();
        var totalLodes = new Dictionary<MotherlodeType, int>();
        var allFields = new List<(ResourceType Type, int X, int Z, BiomeType Biome, bool Starter)>();
        var allLodes = new List<(MotherlodeType Kind, int X, int Z)>();
        for (int dz = -radius; dz <= radius; dz++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                int cx = spawnChunkX + dx;
                int cz = spawnChunkZ + dz;
                GeneratedChunk generated = generator.Generate(cx, cz);
                var biomes = CountBiomes(generated.Chunk);
                var fields = CountFields(generated);
                Merge(totalBiomes, biomes);
                Merge(totalFields, fields);
                foreach ((MotherlodeType kind, int x, int z) in generated.Motherlodes)
                {
                    totalLodes[kind] = totalLodes.GetValueOrDefault(kind) + 1;
                    allLodes.Add((kind, x, z));
                }
                foreach ((ResourceType type, int x, int z) in generated.Fields)
                {
                    allFields.Add((type, x, z, BiomeOf(generated.Chunk, x, z), false));
                }
                foreach ((ResourceType type, int x, int z) in generated.StarterFields)
                {
                    allFields.Add((type, x, z, BiomeOf(generated.Chunk, x, z), true));
                }

                int fieldCount = fields.Values.Sum();
                string label = dx == 0 && dz == 0 ? "  (spawn)" : "";
                Console.WriteLine($"Chunk ({cx}, {cz}) offset ({dx:+0;-0;0}, {dz:+0;-0;0}){label}: {fieldCount} fields");
                Console.WriteLine($"  biomes: {Shares(biomes, b => b.ToString())}");
                Console.WriteLine($"  fields: {Shares(fields, ResourceName)}");
                foreach ((MotherlodeType kind, int x, int z) in generated.Motherlodes)
                {
                    Console.WriteLine($"  motherlode: {LodeText(kind)} at ({x}, {z})");
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine($"Totals over {side * side} chunks: {totalFields.Values.Sum()} fields");
        Console.WriteLine($"  biomes: {Shares(totalBiomes, b => b.ToString())}");
        Console.WriteLine("  fields:");
        int total = totalFields.Values.Sum();
        foreach (ResourceType type in Enum.GetValues<ResourceType>())
        {
            if (totalFields.TryGetValue(type, out int count))
            {
                Console.WriteLine($"    {ResourceName(type),-14} {count,5}  {Percent(count, total),6}");
            }
        }
        Console.WriteLine(totalLodes.Count == 0 ? "  motherlodes: none" : "  motherlodes:");
        foreach ((MotherlodeType kind, int count) in totalLodes)
        {
            Console.WriteLine($"    {count} x {LodeText(kind)}");
        }

        (int X, int Z) spawn = generator.SpawnCell;
        foreach (ResourceType find in finds.Distinct())
        {
            var matches = allFields
                .Where(f => f.Type == find)
                .OrderBy(f => Distance(spawn, f.X, f.Z))
                .ToList();
            Console.WriteLine();
            Console.WriteLine($"{ResourceName(find)} fields in the grid: {matches.Count}");
            if (matches.Count > 0)
            {
                Console.WriteLine($"    {"map cell",-14} {"chunk",-10} {"from spawn",-16} {"distance",8}  biome");
            }
            foreach ((ResourceType _, int x, int z, BiomeType biome, bool starter) in matches)
            {
                string cell = $"({x}, {z})";
                string chunk = $"({Chunk.Of(x)}, {Chunk.Of(z)})";
                string offset = $"({x - spawn.X:+0;-0;0}, {z - spawn.Z:+0;-0;0})";
                string note = starter ? "  starter set" : "";
                Console.WriteLine($"    {cell,-14} {chunk,-10} {offset,-16} {Distance(spawn, x, z),8:0.0}  {biome}{note}");
            }
            var lodes = allLodes
                .Where(l => MotherlodeDefs.For(l.Kind).Yields.Any(y => y.Type == find))
                .OrderBy(l => Distance(spawn, l.X, l.Z))
                .ToList();
            foreach ((MotherlodeType kind, int x, int z) in lodes)
            {
                Console.WriteLine($"    motherlode {LodeText(kind)} at ({x}, {z}), distance {Distance(spawn, x, z):0.0}");
            }
        }
        return 0;
    }

    /// <summary>The repo root: the nearest folder up from here holding Telaelus.slnx, else the current folder.</summary>
    private static string RepoRoot()
    {
        string? dir = Directory.GetCurrentDirectory();
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir, "Telaelus.slnx")))
            {
                return dir;
            }
            dir = Path.GetDirectoryName(dir);
        }
        return Directory.GetCurrentDirectory();
    }

    /// <summary>A resource by its enum name or display name, ignoring case and spaces.</summary>
    private static ResourceType? ParseResource(string text)
    {
        string wanted = text.Replace(" ", "");
        foreach (ResourceType type in Enum.GetValues<ResourceType>())
        {
            if (string.Equals(type.ToString(), wanted, StringComparison.OrdinalIgnoreCase)
                || string.Equals(ResourceName(type).Replace(" ", ""), wanted, StringComparison.OrdinalIgnoreCase))
            {
                return type;
            }
        }
        return null;
    }

    private static BiomeType BiomeOf(Chunk chunk, int x, int z)
    {
        return chunk.BiomeAt(x - Chunk.Origin(chunk.ChunkX), z - Chunk.Origin(chunk.ChunkZ));
    }

    /// <summary>Straight-line distance in map cells from the spawn cell.</summary>
    private static double Distance((int X, int Z) spawn, int x, int z)
    {
        int dx = x - spawn.X;
        int dz = z - spawn.Z;
        return Math.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>A save path as given, or a save name looked up in the game's saves folder.</summary>
    private static string ResolveSave(string save)
    {
        if (File.Exists(save))
        {
            return save;
        }
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Godot", "app_userdata", "Telaelus", "saves");
        string named = Path.Combine(folder, save.EndsWith(".save", StringComparison.OrdinalIgnoreCase) ? save : save + ".save");
        if (File.Exists(named))
        {
            return named;
        }
        throw new FileNotFoundException($"No save at {save} or {named}");
    }

    private static Dictionary<BiomeType, int> CountBiomes(Chunk chunk)
    {
        var counts = new Dictionary<BiomeType, int>();
        for (int x = 0; x < Chunk.Size; x++)
        {
            for (int z = 0; z < Chunk.Size; z++)
            {
                BiomeType biome = chunk.BiomeAt(x, z);
                counts[biome] = counts.GetValueOrDefault(biome) + 1;
            }
        }
        return counts;
    }

    /// <summary>The chunk's fields by type: rolled fields and the starter set (motherlodes are listed apart).</summary>
    private static Dictionary<ResourceType, int> CountFields(GeneratedChunk generated)
    {
        var counts = new Dictionary<ResourceType, int>();
        foreach ((ResourceType type, int _, int _) in generated.Fields.Concat(generated.StarterFields))
        {
            counts[type] = counts.GetValueOrDefault(type) + 1;
        }
        return counts;
    }

    private static void Merge<T>(Dictionary<T, int> into, Dictionary<T, int> from) where T : notnull
    {
        foreach ((T key, int count) in from)
        {
            into[key] = into.GetValueOrDefault(key) + count;
        }
    }

    /// <summary>"Wood 12 (40.0%), Stone 3 (10.0%)", largest first; "none" when empty.</summary>
    private static string Shares<T>(Dictionary<T, int> counts, Func<T, string> name) where T : notnull
    {
        int total = counts.Values.Sum();
        if (total == 0)
        {
            return "none";
        }
        return string.Join(", ", counts
            .OrderByDescending(pair => pair.Value)
            .Select(pair => $"{name(pair.Key)} {pair.Value} ({Percent(pair.Value, total)})"));
    }

    private static string Percent(int count, int total)
    {
        return $"{100.0 * count / total:0.0}%";
    }

    private static string ResourceName(ResourceType type)
    {
        return ResourceDefs.For(type).Name;
    }

    private static string LodeText(MotherlodeType kind)
    {
        MotherlodeDef def = MotherlodeDefs.For(kind);
        return $"{def.Name} [{string.Join(", ", def.Yields.Select(y => $"{ResourceName(y.Type)} {y.Share:P0}"))}]";
    }
}
