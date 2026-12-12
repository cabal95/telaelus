using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Planning;

namespace Telaelus.Bots.Run;

/// <summary>The statistics of one measure over the runs that have it, in game seconds.</summary>
public sealed record Stat(string Name, int Runs, double Mean, double StdDev, double CiLow, double CiHigh, double Median, double P10, double P90)
{
    public static Stat Of(string name, IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            return new Stat(name, 0, 0, 0, 0, 0, 0, 0, 0);
        }
        double[] sorted = values.OrderBy(v => v).ToArray();
        double mean = sorted.Average();
        double sd = sorted.Length > 1 ? Math.Sqrt(sorted.Sum(v => (v - mean) * (v - mean)) / (sorted.Length - 1)) : 0;
        double half = 1.96 * sd / Math.Sqrt(sorted.Length);
        return new Stat(name, sorted.Length, R(mean), R(sd), R(Math.Max(0, mean - half)), R(mean + half),
            R(Percentile(sorted, 0.5)), R(Percentile(sorted, 0.1)), R(Percentile(sorted, 0.9)));
    }

    private static double Percentile(double[] sorted, double p)
    {
        double rank = p * (sorted.Length - 1);
        int low = (int)Math.Floor(rank);
        int high = Math.Min(sorted.Length - 1, low + 1);
        return sorted[low] + (sorted[high] - sorted[low]) * (rank - low);
    }

    private static double R(double v)
    {
        return Math.Round(v, 1);
    }
}

/// <summary>Wall seconds spent in the bots' thinks, in stepping the sim, and in taking and writing snapshots and task logs.</summary>
public sealed record WallTimes(double Think, double Sim, double Snapshots)
{
    /// <summary>Wall seconds in each think pass over every run, by pass name.</summary>
    public SortedDictionary<string, double> Passes { get; init; } = new();

    /// <summary>The five passes that took the most think time, with their shares.</summary>
    public string PassLine()
    {
        double all = Math.Max(Passes.Values.Sum(), 0.001);
        return "Think by pass: " + string.Join(", ", Passes.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).Take(5)
            .Select(pair => $"{pair.Key} {pair.Value:0.0}s ({pair.Value / all:P0})"));
    }

    /// <summary>The placement searches over every run, by building, purpose, and outcome, costliest first.</summary>
    public IReadOnlyList<SearchRow> Searches { get; init; } = Array.Empty<SearchRow>();

    /// <summary>The three kinds of placement search that took the most time, with their counts.</summary>
    public string SearchLine()
    {
        return "Costliest searches: " + string.Join("; ", Searches.Take(3)
            .Select(row => $"{row.Building} ({row.Purpose}), {row.Outcome}: {row.Count} in {row.Seconds:0.0}s"));
    }

    public string Line()
    {
        double all = Math.Max(Think + Sim + Snapshots, 0.001);
        return $"Wall time: think {Think:0.0}s ({Think / all:P0}), sim {Sim:0.0}s ({Sim / all:P0}), snapshots {Snapshots:0.0}s ({Snapshots / all:P0})";
    }
}

/// <summary>One group of runs (all of them, or one world seed's) summarized.</summary>
public sealed record SummaryGroup(
    string Name,
    int Runs,
    IReadOnlyList<Stat> Milestones,
    IReadOnlyList<Stat> Capacity,
    IReadOnlyList<Stat> Idle,
    IReadOnlyList<Stat> StorageBlocked,
    IReadOnlyList<Stat> Exploration,
    IReadOnlyList<Stat> ExploringTime);

/// <summary>
/// A set of runs summarized: outcome counts, unwinnable, stalled and crashed runs, fallbacks, refused
/// commands, and per group the statistics of each milestone, capacity shortfall, idle reason, and
/// storage wait over the runs that played (not the unwinnable ones).
/// </summary>
public sealed record Summary(
    string Label,
    string Goal,
    string Commit,
    IReadOnlyDictionary<string, int> Outcomes,
    IReadOnlyList<string> Unwinnable,
    IReadOnlyList<string> Stalled,
    IReadOnlyDictionary<string, int> Blockers,
    IReadOnlyList<string> Crashed,
    IReadOnlyDictionary<string, int> Fallbacks,
    IReadOnlyDictionary<string, int> Refused,
    IReadOnlyList<SummaryGroup> Groups)
{
    private const int TopIdle = 10;

    /// <summary>Wall seconds over every run, in thinks, sim steps, and snapshots.</summary>
    public WallTimes Wall { get; init; } = new(0, 0, 0);

    public static Summary Of(string label, string goal, string commit, IReadOnlyList<RunReport> reports)
    {
        var outcomes = Enum.GetValues<RunOutcome>()
            .ToDictionary(o => o.ToString(), o => reports.Count(r => r.Outcome == o));
        var unwinnable = reports.Where(r => r.Outcome == RunOutcome.Unwinnable)
            .Select(r => $"{r.WorldSeed}-{r.BotSeed}: {r.Blocker}")
            .ToList();
        var stalled = reports.Where(r => r.Outcome == RunOutcome.Stalled)
            .Select(r => $"{r.WorldSeed}-{r.BotSeed}: {r.Blocker}")
            .ToList();
        reports = reports.Where(r => r.Outcome != RunOutcome.Unwinnable).ToList();
        var blockers = reports.Where(r => r.Outcome == RunOutcome.Stalled)
            .GroupBy(r => r.Blocker ?? "unknown")
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count());
        var crashed = reports.Where(r => r.Outcome == RunOutcome.Crashed)
            .Select(r => $"{r.WorldSeed}-{r.BotSeed}: {r.Crash?.Split('\n')[0].Trim()}")
            .ToList();
        var fallbacks = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var refused = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (RunReport report in reports)
        {
            foreach (Milestone milestone in report.Milestones.Where(m => m.Name.Contains(" to ")))
            {
                fallbacks[milestone.Name] = fallbacks.GetValueOrDefault(milestone.Name) + 1;
            }
            foreach ((string kind, int count) in report.Refused)
            {
                refused[kind] = refused.GetValueOrDefault(kind) + count;
            }
        }
        var groups = new List<SummaryGroup>
        {
            GroupOf("All runs", reports)
        };
        if (reports.Select(r => r.WorldSeed).Distinct().Count() > 1 && reports.Select(r => r.BotSeed).Distinct().Count() > 1)
        {
            foreach (IGrouping<int, RunReport> world in reports.GroupBy(r => r.WorldSeed).OrderBy(g => g.Key))
            {
                groups.Add(GroupOf($"World {world.Key}", world.ToList()));
            }
        }
        return new Summary(label, goal, commit, outcomes, unwinnable, stalled, blockers, crashed, fallbacks, refused, groups)
        {
            Wall = new WallTimes(
                Math.Round(reports.Sum(r => r.WallThinkSeconds), 1),
                Math.Round(reports.Sum(r => r.WallSimSeconds), 1),
                Math.Round(reports.Sum(r => r.WallSnapshotSeconds), 1))
            {
                Passes = new SortedDictionary<string, double>(reports.SelectMany(r => r.WallPassSeconds)
                    .GroupBy(pair => pair.Key)
                    .ToDictionary(group => group.Key, group => Math.Round(group.Sum(pair => pair.Value), 1))),
                Searches = reports.SelectMany(r => r.SpotSearches)
                    .GroupBy(row => (row.Building, row.Purpose, row.Outcome))
                    .Select(group => new SearchRow(group.Key.Building, group.Key.Purpose, group.Key.Outcome,
                        group.Sum(row => row.Count), Math.Round(group.Sum(row => row.Seconds), 1)))
                    .OrderByDescending(row => row.Seconds)
                    .ThenBy(row => row.Building, StringComparer.Ordinal)
                    .ThenBy(row => row.Purpose, StringComparer.Ordinal)
                    .ThenBy(row => row.Outcome, StringComparer.Ordinal)
                    .ToList()
            }
        };
    }

    private static SummaryGroup GroupOf(string name, IReadOnlyList<RunReport> reports)
    {
        var order = new List<string>();
        var times = new Dictionary<string, List<double>>();
        foreach (RunReport report in reports)
        {
            foreach (Milestone milestone in report.Milestones)
            {
                if (!times.TryGetValue(milestone.Name, out List<double>? list))
                {
                    list = new List<double>();
                    times[milestone.Name] = list;
                    order.Add(milestone.Name);
                }
                list.Add(milestone.Seconds);
            }
        }
        var milestones = order
            .Select(m => Stat.Of(m, times[m]))
            .OrderBy(s => s.Median)
            .ThenBy(s => s.Name, StringComparer.Ordinal)
            .ToList();

        var capacity = new List<Stat>();
        foreach (string type in reports.SelectMany(r => r.Capacity.Select(c => c.Type)).Distinct())
        {
            capacity.Add(Stat.Of($"{type} brownout", reports.Select(r => r.Capacity.First(c => c.Type == type).BrownoutSeconds).ToList()));
            capacity.Add(Stat.Of($"{type} blackout", reports.Select(r => r.Capacity.First(c => c.Type == type).BlackoutSeconds).ToList()));
        }

        var idle = reports.SelectMany(r => r.Idle.Keys).Distinct()
            .Select(reason => Stat.Of(reason, reports.Select(r => r.Idle.GetValueOrDefault(reason)).ToList()))
            .OrderByDescending(s => s.Mean)
            .ThenBy(s => s.Name, StringComparer.Ordinal)
            .Take(TopIdle)
            .ToList();

        var blocked = reports.SelectMany(r => r.Storage.Where(s => s.BlockedSeconds > 0).Select(s => s.Resource)).Distinct()
            .Select(resource => Stat.Of(resource, reports.Select(r => r.Storage.FirstOrDefault(s => s.Resource == resource)?.BlockedSeconds ?? 0).ToList()))
            .OrderByDescending(s => s.Mean)
            .ThenBy(s => s.Name, StringComparer.Ordinal)
            .ToList();
        List<ExplorationMetrics> explored = reports.Where(r => r.Exploration is not null).Select(r => r.Exploration!).ToList();
        var exploration = new List<Stat>();
        var exploringTime = new List<Stat>();
        if (explored.Count > 0)
        {
            exploration.Add(Stat.Of("Explored map cells", explored.Select(e => (double)e.ExploredCells).ToList()));
            exploration.Add(Stat.Of("Farthest explored (map cells)", explored.Select(e => e.FarthestCells).ToList()));
            exploration.Add(Stat.Of("Bridges built", reports.Select(r => (double)r.Bridges).ToList()));
            foreach (string resource in explored.SelectMany(e => e.NearestField.Keys).Distinct().OrderBy(r => r, StringComparer.Ordinal))
            {
                // Over the runs that know a field of it.
                exploration.Add(Stat.Of($"Nearest {resource} (map cells)",
                    explored.Where(e => e.NearestField.ContainsKey(resource)).Select(e => e.NearestField[resource]).ToList()));
            }
            exploringTime.Add(Stat.Of("Exploring", explored.Select(e => e.ExploringSeconds).ToList()));
        }
        return new SummaryGroup(name, reports.Count, milestones, capacity, idle, blocked, exploration, exploringTime);
    }

    public string Markdown()
    {
        var md = new StringBuilder();
        md.AppendLine($"# Bot runs: {Label}");
        md.AppendLine();
        md.AppendLine($"Goal `{Goal}`, commit `{Commit}`.");
        md.AppendLine();
        md.AppendLine("Outcomes: " + string.Join(", ", Outcomes.Select(pair => $"{pair.Value} {pair.Key}")) + ".");
        md.AppendLine();
        md.AppendLine(Wall.Line() + ".");
        md.AppendLine();
        md.AppendLine(Wall.PassLine() + ".");
        md.AppendLine();
        if (Wall.Searches.Count > 0)
        {
            md.AppendLine(Wall.SearchLine() + ".");
            md.AppendLine();
        }
        if (Unwinnable.Count > 0)
        {
            md.AppendLine("## Unwinnable");
            md.AppendLine();
            foreach (string run in Unwinnable)
            {
                md.AppendLine($"- {run}");
            }
            md.AppendLine();
        }
        if (Stalled.Count > 0)
        {
            md.AppendLine("## Stalled");
            md.AppendLine();
            if (Stalled.Count > 20)
            {
                foreach ((string blocker, int count) in Blockers)
                {
                    md.AppendLine($"- {count} runs: {blocker}");
                }
            }
            else
            {
                foreach (string run in Stalled)
                {
                    md.AppendLine($"- {run}");
                }
            }
            md.AppendLine();
        }
        if (Crashed.Count > 0)
        {
            md.AppendLine("## Crashed");
            md.AppendLine();
            foreach (string run in Crashed)
            {
                md.AppendLine($"- {run}");
            }
            md.AppendLine();
        }
        if (Fallbacks.Count > 0)
        {
            md.AppendLine("## Fallbacks");
            md.AppendLine();
            foreach ((string fallback, int count) in Fallbacks)
            {
                md.AppendLine($"- {fallback}: {count} runs");
            }
            md.AppendLine();
        }
        if (Refused.Count > 0)
        {
            md.AppendLine("## Refused commands");
            md.AppendLine();
            foreach ((string kind, int count) in Refused)
            {
                md.AppendLine($"- {kind}: {count}");
            }
            md.AppendLine();
        }
        foreach (SummaryGroup group in Groups)
        {
            md.AppendLine($"## {group.Name} ({group.Runs} runs)");
            md.AppendLine();
            Table(md, "Milestone", group.Milestones, withRuns: true);
            Table(md, "Capacity shortfall (game time)", group.Capacity, withRuns: false);
            Table(md, "Idle reason (building time)", group.Idle, withRuns: false);
            if (group.StorageBlocked.Count > 0)
            {
                Table(md, "Storage blocked (game time)", group.StorageBlocked, withRuns: false);
            }
            if (group.Exploration.Count > 0)
            {
                Table(md, "Exploration", group.Exploration, withRuns: true, asTime: false);
                Table(md, "Player time", group.ExploringTime, withRuns: false);
            }
        }
        return md.ToString();
    }

    private static void Table(StringBuilder md, string title, IReadOnlyList<Stat> stats, bool withRuns, bool asTime = true)
    {
        string F(double value) => asTime ? BomReport.Time(value) : value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        md.AppendLine($"| {title} |" + (withRuns ? " Runs |" : "") + " Mean | SD | 95% CI | Median | P10 | P90 |");
        md.AppendLine("|---|" + (withRuns ? "---|" : "") + "---|---|---|---|---|---|");
        foreach (Stat stat in stats)
        {
            md.AppendLine($"| {stat.Name} |" + (withRuns ? $" {stat.Runs} |" : "")
                + $" {F(stat.Mean)} | {F(stat.StdDev)} | {F(stat.CiLow)} to {F(stat.CiHigh)}"
                + $" | {F(stat.Median)} | {F(stat.P10)} | {F(stat.P90)} |");
        }
        md.AppendLine();
    }
}
