using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Telaelus.Bots.Run;

/// <summary>
/// One run read back from its report: its outcome, game hours, blackout hours, milestone hours by
/// name, think seconds, and command digest (the last two null in a report from before they were kept).
/// </summary>
public sealed record ComparedRun(string Outcome, double Hours, double BlackoutHours, IReadOnlyDictionary<string, double> Milestones,
    double? ThinkSeconds = null, string? Digest = null);

/// <summary>
/// Sets two batch folders side by side from their run reports: a row per run, totals over the runs
/// both hold, the paired change in game time (one bot seed of a world swings by hours on unchanged
/// code, so a change is judged on the mean over many runs, not on one), the change per world over
/// its bot seeds, the runs whose outcome changed, and the milestones that moved more than
/// <see cref="MovedHours"/> or appear in only one. It only reads the folders.
/// </summary>
public static class Compare
{
    public const double MovedHours = 0.5;

    public static string Markdown(string baselineDir, string runDir)
    {
        SortedDictionary<string, ComparedRun> baseline = Load(baselineDir);
        SortedDictionary<string, ComparedRun> run = Load(runDir);
        List<string> both = baseline.Keys.Intersect(run.Keys).OrderBy(SeedOrder).ToList();
        var md = new StringBuilder();
        md.AppendLine($"# Compare: {Path.GetFileName(Path.TrimEndingDirectorySeparator(baselineDir))} to {Path.GetFileName(Path.TrimEndingDirectorySeparator(runDir))}");
        md.AppendLine();
        md.AppendLine("| Run | Baseline | Run | Change | Blackout |");
        md.AppendLine("|---|---|---|---|---|");
        foreach (string key in both)
        {
            ComparedRun a = baseline[key];
            ComparedRun b = run[key];
            md.AppendLine($"| {key} | {a.Outcome} {Hours(a.Hours)} | {b.Outcome} {Hours(b.Hours)} | {Change(b.Hours - a.Hours)} | {Hours(a.BlackoutHours)} to {Hours(b.BlackoutHours)} |");
        }
        md.AppendLine();
        AppendTotals(md, both.Select(key => baseline[key]).ToList(), both.Select(key => run[key]).ToList());
        AppendPaired(md, both, baseline, run);
        AppendWorlds(md, both, baseline, run);
        AppendOutcomesChanged(md, both, baseline, run);
        AppendMoved(md, both, baseline, run);
        List<string> only = baseline.Keys.Except(run.Keys).Select(key => $"{key} (baseline only)")
            .Concat(run.Keys.Except(baseline.Keys).Select(key => $"{key} (run only)"))
            .ToList();
        if (only.Count > 0)
        {
            md.AppendLine("## Left out");
            md.AppendLine();
            foreach (string line in only)
            {
                md.AppendLine($"- {line}");
            }
            md.AppendLine();
        }
        return md.ToString();
    }

    /// <summary>Every run report in a batch folder's <c>runs/</c>, keyed "world-bot".</summary>
    public static SortedDictionary<string, ComparedRun> Load(string dir)
    {
        string runs = Path.Combine(dir, "runs");
        if (!Directory.Exists(runs))
        {
            throw new DirectoryNotFoundException($"No runs/ folder in {dir}.");
        }
        var loaded = new SortedDictionary<string, ComparedRun>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(runs, "*.json"))
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = document.RootElement;
            double blackout = root.GetProperty("Capacity").EnumerateArray()
                .Where(c => c.GetProperty("Type").GetString() == "Power")
                .Select(c => c.GetProperty("BlackoutSeconds").GetDouble())
                .FirstOrDefault();
            var milestones = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (JsonElement milestone in root.GetProperty("Milestones").EnumerateArray())
            {
                milestones[milestone.GetProperty("Name").GetString()!] = milestone.GetProperty("Seconds").GetDouble() / 3600;
            }
            string key = $"{root.GetProperty("WorldSeed").GetInt32()}-{root.GetProperty("BotSeed").GetInt32()}";
            double? think = root.TryGetProperty("WallThinkSeconds", out JsonElement thinkElement) ? thinkElement.GetDouble() : null;
            string? digest = root.TryGetProperty("CommandDigest", out JsonElement digestElement) ? digestElement.GetString() : null;
            loaded[key] = new ComparedRun(root.GetProperty("Outcome").GetString()!, root.GetProperty("GameSeconds").GetDouble() / 3600,
                blackout / 3600, milestones, think, digest);
        }
        return loaded;
    }

    private static void AppendTotals(StringBuilder md, IReadOnlyList<ComparedRun> a, IReadOnlyList<ComparedRun> b)
    {
        md.AppendLine("## Totals");
        md.AppendLine();
        md.AppendLine("| | Baseline | Run |");
        md.AppendLine("|---|---|---|");
        md.AppendLine($"| Outcomes | {Outcomes(a)} | {Outcomes(b)} |");
        md.AppendLine($"| Total game time | {Hours(a.Sum(r => r.Hours))} | {Hours(b.Sum(r => r.Hours))} |");
        md.AppendLine($"| Total blackout | {Hours(a.Sum(r => r.BlackoutHours))} | {Hours(b.Sum(r => r.BlackoutHours))} |");
        md.AppendLine($"| Median | {Hours(Median(a))} | {Hours(Median(b))} |");
        if (a.All(r => r.ThinkSeconds is not null) && b.All(r => r.ThinkSeconds is not null))
        {
            md.AppendLine($"| Think time | {Seconds(a.Sum(r => r.ThinkSeconds!.Value))} | {Seconds(b.Sum(r => r.ThinkSeconds!.Value))} |");
        }
        md.AppendLine();
    }

    /// <summary>
    /// The mean change in game time over the runs that reached the goal in both, with its standard
    /// error, how many got faster or slower, and how many played exactly as before.
    /// </summary>
    private static void AppendPaired(StringBuilder md, List<string> keys, SortedDictionary<string, ComparedRun> baseline, SortedDictionary<string, ComparedRun> run)
    {
        double[] changes = keys.Where(key => baseline[key].Outcome == "Reached" && run[key].Outcome == "Reached")
            .Select(key => run[key].Hours - baseline[key].Hours)
            .ToArray();
        if (changes.Length == 0)
        {
            return;
        }
        double mean = changes.Average();
        string error = changes.Length > 1
            ? $" ± {Math.Sqrt(changes.Sum(c => (c - mean) * (c - mean)) / (changes.Length - 1) / changes.Length).ToString("0.00", CultureInfo.InvariantCulture)} h"
            : "";
        int identical = keys.Count(key => baseline[key].Digest is string digest && digest == run[key].Digest);
        md.AppendLine("## Paired change");
        md.AppendLine();
        md.AppendLine($"Over the {changes.Length} runs that reached the goal in both: {(mean >= 0 ? "+" : "")}{mean.ToString("0.00", CultureInfo.InvariantCulture)} h per run{error} (standard error), "
            + $"{changes.Count(c => c < -SameHours)} faster, {changes.Count(c => c > SameHours)} slower. {identical} of {keys.Count} runs played exactly as before (same commands).");
        md.AppendLine();
    }

    /// <summary>Changes under this many hours count as neither faster nor slower.</summary>
    private const double SameHours = 0.005;

    /// <summary>Each world's mean over its bot seeds, when any world was played with more than one.</summary>
    private static void AppendWorlds(StringBuilder md, List<string> keys, SortedDictionary<string, ComparedRun> baseline, SortedDictionary<string, ComparedRun> run)
    {
        List<IGrouping<int, string>> worlds = keys.GroupBy(key => SeedOrder(key).Item1).OrderBy(g => g.Key).ToList();
        if (worlds.All(world => world.Count() < 2))
        {
            return;
        }
        md.AppendLine("## By world");
        md.AppendLine();
        md.AppendLine("| World | Runs | Baseline mean | Run mean | Change | Not reached |");
        md.AppendLine("|---|---|---|---|---|---|");
        foreach (IGrouping<int, string> world in worlds)
        {
            double a = world.Average(key => baseline[key].Hours);
            double b = world.Average(key => run[key].Hours);
            int missedA = world.Count(key => baseline[key].Outcome != "Reached");
            int missedB = world.Count(key => run[key].Outcome != "Reached");
            string missed = missedA + missedB == 0 ? "" : $"{missedA} to {missedB}";
            md.AppendLine($"| {world.Key} | {world.Count()} | {Hours(a)} | {Hours(b)} | {Change(b - a)} | {missed} |");
        }
        md.AppendLine();
    }

    private static void AppendOutcomesChanged(StringBuilder md, List<string> keys, SortedDictionary<string, ComparedRun> baseline, SortedDictionary<string, ComparedRun> run)
    {
        List<string> changed = keys.Where(key => baseline[key].Outcome != run[key].Outcome).ToList();
        if (changed.Count == 0)
        {
            return;
        }
        md.AppendLine("## Outcomes changed");
        md.AppendLine();
        foreach (string key in changed)
        {
            md.AppendLine($"- {key}: {baseline[key].Outcome} {Hours(baseline[key].Hours)} to {run[key].Outcome} {Hours(run[key].Hours)}");
        }
        md.AppendLine();
    }

    private static void AppendMoved(StringBuilder md, List<string> keys, SortedDictionary<string, ComparedRun> baseline, SortedDictionary<string, ComparedRun> run)
    {
        var lines = new List<string>();
        foreach (string key in keys)
        {
            IReadOnlyDictionary<string, double> a = baseline[key].Milestones;
            IReadOnlyDictionary<string, double> b = run[key].Milestones;
            var moved = new List<string>();
            foreach (string name in a.Keys.Union(b.Keys).OrderBy(name => Math.Min(a.GetValueOrDefault(name, double.MaxValue), b.GetValueOrDefault(name, double.MaxValue))))
            {
                bool inA = a.TryGetValue(name, out double at);
                bool inB = b.TryGetValue(name, out double bt);
                if (inA && inB && Math.Abs(bt - at) > MovedHours)
                {
                    moved.Add($"{name} {Hours(at)} to {Hours(bt)}");
                }
                else if (inA != inB)
                {
                    moved.Add(inA ? $"{name} {Hours(at)} (baseline only)" : $"{name} {Hours(bt)} (run only)");
                }
            }
            if (moved.Count > 0)
            {
                lines.Add($"- {key}: {string.Join("; ", moved)}");
            }
        }
        if (lines.Count == 0)
        {
            return;
        }
        md.AppendLine("## Milestones moved");
        md.AppendLine();
        foreach (string line in lines)
        {
            md.AppendLine(line);
        }
        md.AppendLine();
    }

    private static string Outcomes(IReadOnlyList<ComparedRun> runs)
    {
        return string.Join(", ", runs.GroupBy(r => r.Outcome).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Count()} {g.Key}"));
    }

    private static double Median(IReadOnlyList<ComparedRun> runs)
    {
        if (runs.Count == 0)
        {
            return 0;
        }
        double[] sorted = runs.Select(r => r.Hours).OrderBy(h => h).ToArray();
        int mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    private static (int, int) SeedOrder(string key)
    {
        string[] parts = key.Split('-');
        return (int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    private static string Hours(double hours)
    {
        return hours.ToString("0.0", CultureInfo.InvariantCulture) + " h";
    }

    private static string Seconds(double seconds)
    {
        return seconds.ToString("#,0", CultureInfo.InvariantCulture) + " s";
    }

    private static string Change(double hours)
    {
        return (hours >= 0 ? "+" : "") + hours.ToString("0.0", CultureInfo.InvariantCulture) + " h";
    }
}
