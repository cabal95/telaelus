using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Bots.Run;
using Telaelus.Bots.Space;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots;

/// <summary>
/// Engine-free tools that plan and play the game to test balance. Commands: <c>bom</c> prints what
/// a goal costs, worked out from the definitions alone; <c>check</c> judges whether worlds can meet a
/// goal from the fields in the bot's reach; <c>run</c> plays the game headless with bots, many at
/// once, and writes a report per run and a summary.
/// </summary>
public static class Program
{
    private const string Usage =
        "Usage: dotnet run --project src/Telaelus.Bots -- <command> [options]\n"
        + "Commands:\n"
        + "  bom [--goal <goal>] [--prefer <resource>]... [--json]\n"
        + "      What a goal costs: buildings, research, items, and raw resources.\n"
        + "      --goal    launch (default), tier:<n>, item:<resource>:<count>, building:<type>[:<level>]\n"
        + "      --prefer  a resource to pick wherever it is an option (\"Charcoal\"); repeatable\n"
        + "      --json    print JSON instead of Markdown\n"
        + "  check [--seeds <list>] [--goal <goal>] [--prefer <resource>]... [--radius <map cells>]\n"
        + "      [--planet <Starter|Barren|Ice>] [--json]\n"
        + "      Whether each world can meet the goal from the fields within the bot's explore radius\n"
        + "      (default 320), without playing it: the verdict and the tightest resource per world.\n"
        + "  run [--seeds <list>] [--bot-seeds <list>] [--goal <goal>] [--label <name>] [--max-hours <h>]\n"
        + "      [--snapshot-minutes <m>] [--think-seconds <s>] [--threads <n>] [--planet <Starter|Barren|Ice>]\n"
        + "      [--force] [--out <dir>]\n"
        + "      Plays every world seed with every bot seed (lists like 1-24 or 3,7,10-12; defaults 1-24 and 1).\n"
        + "      A world the pre-check finds unwinnable ends at once; --force plays it anyway.\n"
        + "      --think-seconds sets how often the bot thinks (default 5), and sooner when the player's walk ends;\n"
        + "      its actions per think scale with it.\n"
        + "      Writes runs/<world>-<bot>.json, .snapshots.jsonl (every --snapshot-minutes, default 5)\n"
        + "      and .tasks.jsonl, summary.json, and summary.md to --out\n"
        + "      (default test-output/bots/<timestamp>-<label>/).\n"
        + "  compare <baseline dir> <run dir>\n"
        + "      Two batches side by side: a row per run, milestones that moved, and totals.\n"
        + "  explored --save <name or path>\n"
        + "      How much of the world a save has explored, measured the same way as a run's report.\n"
        + "  ai-bench [--ships <n>] [--seconds <s>] [--seed <n>] [--armed] [--baseline <file>] [--out <file>]\n"
        + "      What the space AI costs: patrols (default 30 ships) around a weaving Scout, one provoked,\n"
        + "      timed per layer per sim tick (average, 99th percentile, most) with the trees' node visits.\n"
        + "      Writes JSON (default test-output/ai-bench/<timestamp>.json). With --baseline (an earlier\n"
        + "      run's JSON) shows the change and flags, with exit code 1, any average over 20% slower.\n"
        + "      Run it with -c Release.\n"
        + "  ai-arena [--teams <2v2>] [--fights <n>] [--seed <n>] [--scout] [--set <name>=<value>]...\n"
        + "      [--plain] [--trails] [--baseline <summary.json>] [--checks] [--label <name>] [--out <dir>]\n"
        + "      Seeded fights between two teams of armed Patrol ships (default 2v2, 200 fights; at most 3 a side),\n"
        + "      engine-free, measured for wrong fights: wins, flips, dithering, stalemates, hit rates.\n"
        + "      --scout makes the first team one Scout flown by the AI. --set changes an AI number for the\n"
        + "      first team only (--set help lists them). Each ship flies by its own personality round them\n"
        + "      unless --plain. --trails draws each fight from above as a PNG.\n"
        + "      --baseline (an earlier summary.json) flags measures that moved past their tolerance;\n"
        + "      --checks runs the standard direction checks. Writes summary.md, summary.json, fights.jsonl\n"
        + "      (and trails/, checks.md) to --out (default test-output/arena/<timestamp>-<label>/).\n"
        + "      Exit code 1 when a check fails or a measure moved. Run it with -c Release.";

    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        switch (args[0])
        {
            case "bom":
                return Bom(args[1..]);
            case "run":
                return RunBots(args[1..]);
            case "check":
                return Check(args[1..]);
            case "explored":
                return Explored(args[1..]);
            case "compare":
                return CompareBatches(args[1..]);
            case "ai-bench":
                return Bench(args[1..]);
            case "ai-arena":
                return ArenaCommand(args[1..]);
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    private static int Bench(string[] args)
    {
        var options = new AiBenchOptions();
        string? baseline = null;
        string? output = null;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--ships":
                        options = options with { Ships = int.Parse(args[++i]) };
                        break;
                    case "--seconds":
                        options = options with { Seconds = float.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture) };
                        break;
                    case "--seed":
                        options = options with { Seed = int.Parse(args[++i]) };
                        break;
                    case "--armed":
                        options = options with { Armed = true };
                        break;
                    case "--baseline":
                        baseline = args[++i];
                        break;
                    case "--out":
                        output = args[++i];
                        break;
                    default:
                        Console.Error.WriteLine(Usage);
                        return 2;
                }
            }
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        if (options.Ships < 1 || options.Seconds <= 0f)
        {
            Console.Error.WriteLine("ai-bench needs at least one ship and some seconds.");
            return 2;
        }
        string root = Runner.RepoRoot();
        AiBenchResult? before = baseline is null ? null : AiBench.Read(Path.GetFullPath(baseline, root));
        AiBenchResult run = AiBench.Run(options);
        string path = output is null
            ? Path.Combine(root, "test-output", "ai-bench", DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json")
            : Path.GetFullPath(output, root);
        AiBench.Write(run, path);
        Console.Write(AiBench.Report(run, before));
        Console.WriteLine($"wrote {Path.GetRelativePath(root, path)}");
        return before is not null && AiBench.Slower(run, before).Count > 0 ? 1 : 0;
    }

    private static int ArenaCommand(string[] args)
    {
        var options = new ArenaOptions();
        var settings = new List<(string, double)>();
        string? baseline = null;
        string? output = null;
        string label = "arena";
        string teams = "2v2";
        bool scout = false;
        bool checks = false;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--teams":
                        teams = args[++i];
                        break;
                    case "--fights":
                        options = options with { Fights = int.Parse(args[++i]) };
                        break;
                    case "--seed":
                        options = options with { Seed = int.Parse(args[++i]) };
                        break;
                    case "--scout":
                        scout = true;
                        break;
                    case "--set":
                        string set = args[++i];
                        if (set == "help")
                        {
                            foreach (Telaelus.Sim.Space.Ai.AiSettings.Named named in Telaelus.Sim.Space.Ai.AiSettings.All)
                            {
                                double value = named.Get(Telaelus.Sim.Space.Ai.AiSettings.Default);
                                Console.WriteLine($"  {named.Name,-14} {value.ToString(System.Globalization.CultureInfo.InvariantCulture),8}  {named.About}");
                            }
                            return 0;
                        }
                        string[] parts = set.Split('=', 2);
                        if (parts.Length != 2)
                        {
                            throw new FormatException();
                        }
                        double number = double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                        Telaelus.Sim.Space.Ai.AiSettings.Default.With(parts[0], number);
                        settings.Add((parts[0], number));
                        break;
                    case "--trails":
                        options = options with { Trails = true };
                        break;
                    case "--plain":
                        options = options with { Plain = true };
                        break;
                    case "--baseline":
                        baseline = args[++i];
                        break;
                    case "--checks":
                        checks = true;
                        break;
                    case "--label":
                        label = args[++i];
                        break;
                    case "--out":
                        output = args[++i];
                        break;
                    default:
                        Console.Error.WriteLine(Usage);
                        return 2;
                }
            }
            options = options with
            {
                Teams = Telaelus.Sim.Space.ArenaTeams.Parse(teams, scout),
                Settings = settings
            };
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentException)
        {
            Console.Error.WriteLine(e is ArgumentException ? e.Message : Usage);
            return 2;
        }
        if (options.Fights < 1)
        {
            Console.Error.WriteLine("ai-arena needs at least one fight.");
            return 2;
        }
        string root = Runner.RepoRoot();
        string dir = output is null
            ? Path.Combine(root, "test-output", "arena", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + label)
            : Path.GetFullPath(output, root);
        string? trails = options.Trails ? Path.Combine(dir, "trails") : null;
        if (trails is not null)
        {
            Directory.CreateDirectory(trails);
        }
        ArenaSummary? before = baseline is null ? null : AiArena.ReadSummary(Path.GetFullPath(baseline, root));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        List<FightResult> fights = AiArena.Run(options, trails);
        ArenaSummary summary = AiArena.Summarize(options, fights);
        AiArena.Write(dir, summary, fights, before);
        Console.Write(AiArena.Markdown(summary, before));
        int exit = before is not null && AiArena.Moved(before, summary).Count > 0 ? 1 : 0;
        if (checks)
        {
            List<AiArena.CheckResult> results = AiArena.Checks(options, summary);
            string text = AiArena.ChecksMarkdown(options, results);
            File.WriteAllText(Path.Combine(dir, "checks.md"), text);
            Console.WriteLine();
            Console.Write(text);
            if (results.Any(r => !r.Held))
            {
                exit = 1;
            }
        }
        Console.WriteLine($"wrote {Path.GetRelativePath(root, dir)} in {watch.Elapsed.TotalSeconds:0.0} s");
        return exit;
    }

    private static int CompareBatches(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        string root = Runner.RepoRoot();
        try
        {
            Console.Write(Compare.Markdown(Path.GetFullPath(args[0], root), Path.GetFullPath(args[1], root)));
            return 0;
        }
        catch (DirectoryNotFoundException error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    private static int Explored(string[] args)
    {
        if (args.Length != 2 || args[0] != "--save")
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        string path = ResolveSave(args[1]);
        SaveFile file = SaveFormat.Read(File.ReadAllBytes(path));
        Simulation sim = Simulation.FromSave(file.Sim);
        Console.WriteLine($"Save: {path}");
        foreach (string line in Exploration.Lines(Exploration.Measure(sim)))
        {
            Console.WriteLine(line);
        }
        return 0;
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

    private static int Bom(string[] args)
    {
        Goal goal = new LaunchGoal();
        var preferred = new List<ResourceType>();
        bool json = false;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                string value = i + 1 < args.Length ? args[i + 1] : "";
                switch (args[i])
                {
                    case "--goal":
                        goal = Goal.Parse(value);
                        i++;
                        break;
                    case "--prefer":
                        preferred.Add(ParsePreference(value));
                        i++;
                        break;
                    case "--json":
                        json = true;
                        break;
                    default:
                        Console.Error.WriteLine(Usage);
                        return 2;
                }
            }
        }
        catch (FormatException error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }

        BillOfMaterials bom = BillOfMaterials.For(goal, new InputPreferences(preferred));
        Console.WriteLine(json ? BomReport.Json(bom) : BomReport.Markdown(bom));
        return 0;
    }

    private static int RunBots(string[] args)
    {
        Goal goal = new LaunchGoal();
        IReadOnlyList<int> seeds = SeedList.Parse("1-24");
        IReadOnlyList<int> botSeeds = SeedList.Parse("1");
        string label = "run";
        double maxHours = 10;
        double snapshotMinutes = 5;
        double thinkSeconds = 5;
        int threads = Environment.ProcessorCount;
        bool force = false;
        PlanetDef planet = PlanetDefs.Starter;
        string? outDir = null;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                string value = i + 1 < args.Length ? args[i + 1] : "";
                switch (args[i])
                {
                    case "--seeds":
                        seeds = SeedList.Parse(value);
                        i++;
                        break;
                    case "--bot-seeds":
                        botSeeds = SeedList.Parse(value);
                        i++;
                        break;
                    case "--goal":
                        goal = Goal.Parse(value);
                        i++;
                        break;
                    case "--label":
                        label = value.Length > 0 && value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_')
                            ? value
                            : throw new FormatException($"Bad label \"{value}\": use letters, digits, - and _.");
                        i++;
                        break;
                    case "--max-hours":
                        maxHours = double.TryParse(value, out double hours) && hours > 0
                            ? hours
                            : throw new FormatException($"Bad --max-hours \"{value}\".");
                        i++;
                        break;
                    case "--snapshot-minutes":
                        snapshotMinutes = double.TryParse(value, out double minutes) && minutes > 0
                            ? minutes
                            : throw new FormatException($"Bad --snapshot-minutes \"{value}\".");
                        i++;
                        break;
                    case "--think-seconds":
                        thinkSeconds = double.TryParse(value, out double think) && think > 0
                            ? think
                            : throw new FormatException($"Bad --think-seconds \"{value}\".");
                        i++;
                        break;
                    case "--threads":
                        threads = int.TryParse(value, out int n) && n > 0 ? n : throw new FormatException($"Bad --threads \"{value}\".");
                        i++;
                        break;
                    case "--planet":
                        planet = ParsePlanet(value);
                        i++;
                        break;
                    case "--force":
                        force = true;
                        break;
                    case "--out":
                        outDir = value.Length > 0 ? value : throw new FormatException("--out needs a folder.");
                        i++;
                        break;
                    default:
                        Console.Error.WriteLine(Usage);
                        return 2;
                }
            }
        }
        catch (FormatException error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }

        string root = Runner.RepoRoot();
        string dir = outDir is null
            ? Path.Combine(root, "test-output", "bots", $"{DateTime.Now:yyyyMMdd-HHmmss}-{label}")
            : Path.GetFullPath(outDir, root);
        var options = new RunnerOptions(goal, seeds, botSeeds, label, maxHours, threads, dir, force, snapshotMinutes, thinkSeconds)
        {
            Planet = planet
        };
        IReadOnlyList<RunReport> reports = Runner.RunAll(options, Console.Out);
        return reports.Any(r => r.Outcome == RunOutcome.Crashed) ? 1 : 0;
    }

    private static int Check(string[] args)
    {
        Goal goal = new LaunchGoal();
        IReadOnlyList<int> seeds = SeedList.Parse("1-24");
        var preferred = new List<ResourceType>();
        int radius = new Bot.BotSettings().MaxExploreRadius;
        PlanetDef planet = PlanetDefs.Starter;
        bool json = false;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                string value = i + 1 < args.Length ? args[i + 1] : "";
                switch (args[i])
                {
                    case "--seeds":
                        seeds = SeedList.Parse(value);
                        i++;
                        break;
                    case "--goal":
                        goal = Goal.Parse(value);
                        i++;
                        break;
                    case "--prefer":
                        preferred.Add(ParsePreference(value));
                        i++;
                        break;
                    case "--planet":
                        planet = ParsePlanet(value);
                        i++;
                        break;
                    case "--radius":
                        radius = int.TryParse(value, out int r) && r > 0 ? r : throw new FormatException($"Bad --radius \"{value}\".");
                        i++;
                        break;
                    case "--json":
                        json = true;
                        break;
                    default:
                        Console.Error.WriteLine(Usage);
                        return 2;
                }
            }
        }
        catch (FormatException error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }

        var preferences = new InputPreferences(preferred);
        List<(int World, PreCheckResult Result)> results = seeds
            .AsParallel()
            .AsOrdered()
            .Select(seed => (seed, PreCheck.Of(goal, () => new Simulation(WorldSettings.Generated(seed, planet)), radius, preferences)))
            .ToList();
        Console.WriteLine(json
            ? System.Text.Json.JsonSerializer.Serialize(results.Select(r => new
            {
                r.World,
                r.Result
            }), Runner.Json)
            : PreCheckReport.Markdown(planet.Name == PlanetDefs.Starter.Name ? goal.ToString() : $"{goal} on {planet.Name}", results));
        return 0;
    }

    private static PlanetDef ParsePlanet(string text)
    {
        return PlanetDefs.Find(text) ?? throw new FormatException($"Unknown planet \"{text}\": Starter, Barren, or Ice.");
    }

    /// <summary>A resource that is an option somewhere: an alternative recipe input or a fuel.</summary>
    private static ResourceType ParsePreference(string text)
    {
        if (Names.FindResource(text) is not ResourceType resource)
        {
            throw new FormatException($"Unknown resource \"{text}\". Resources: {Names.AllResources()}");
        }
        if (!InputOptions.IsOption(resource))
        {
            throw new FormatException(
                $"{Names.Of(resource)} is never an option. Options: {string.Join(", ", InputOptions.All())}");
        }
        return resource;
    }
}
