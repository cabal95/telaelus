using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Telaelus.Bots.Bot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Run;

/// <summary>What a set of runs plays: every world seed with every bot seed, and where the reports go.</summary>
public sealed record RunnerOptions(
    Goal Goal,
    IReadOnlyList<int> WorldSeeds,
    IReadOnlyList<int> BotSeeds,
    string Label,
    double MaxHours,
    int Threads,
    string OutDir,
    bool Force = false,
    double SnapshotMinutes = 5,
    double ThinkSeconds = 5)
{
    /// <summary>The planet whose rules make every world.</summary>
    public PlanetDef Planet { get; init; } = PlanetDefs.Starter;

    /// <summary>The goal as the summary names it, with the planet when it is not the Starter one.</summary>
    public string GoalName => Planet.Name == PlanetDefs.Starter.Name ? Goal.ToString() : $"{Goal} on {Planet.Name}";
}

/// <summary>
/// Runs every (world seed, bot seed) pair in parallel, each its own <see cref="BotRun"/>, writes
/// each report and the summary, and prints progress.
/// </summary>
public static class Runner
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters =
        {
            new JsonStringEnumConverter()
        }
    };

    public static IReadOnlyList<RunReport> RunAll(RunnerOptions options, TextWriter console)
    {
        IReadOnlyList<(int World, int Bot)> pairs = SeedList.Pairs(options.WorldSeeds, options.BotSeeds);
        string commit = GitCommit();
        string runsDir = Path.Combine(options.OutDir, "runs");
        Directory.CreateDirectory(runsDir);
        var reports = new RunReport[pairs.Count];
        int finished = 0;
        int lastPercent = 0;
        object gate = new();
        var watch = Stopwatch.StartNew();
        // One run at a time to whichever thread is free, in order: Parallel.For's ranges can queue a
        // long run behind another on one thread while the rest sit idle.
        Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, pairs.Count), EnumerablePartitionerOptions.NoBuffering), new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, options.Threads)
        }, i =>
        {
            (int world, int bot) = pairs[i];
            var spec = new RunSpec(options.Goal, world, bot, options.Label, options.MaxHours, commit)
            {
                Force = options.Force,
                Planet = options.Planet,
                SnapshotMinutes = options.SnapshotMinutes,
                Settings = BotSettings.AtCadence(options.ThinkSeconds)
            };
            RunReport report = BotRun.Play(spec);
            var writing = Stopwatch.StartNew();
            File.WriteAllLines(Path.Combine(runsDir, $"{world}-{bot}.snapshots.jsonl"),
                report.Snapshots.Select(snapshot => JsonSerializer.Serialize(snapshot, SnapshotTaker.Json)));
            File.WriteAllLines(Path.Combine(runsDir, $"{world}-{bot}.tasks.jsonl"),
                report.Tasks.Select(line => JsonSerializer.Serialize(line, SnapshotTaker.Json)));
            if (report.Save is SaveFile save)
            {
                File.WriteAllBytes(Path.Combine(runsDir, $"{world}-{bot}.save"), SaveFormat.Write(save));
            }
            report = report with
            {
                WallSnapshotSeconds = Math.Round(report.WallSnapshotSeconds + writing.Elapsed.TotalSeconds, 3)
            };
            reports[i] = report;
            File.WriteAllText(Path.Combine(runsDir, $"{world}-{bot}.json"), JsonSerializer.Serialize(report, Json));
            int done = Interlocked.Increment(ref finished);
            lock (gate)
            {
                if (pairs.Count <= 100)
                {
                    console.WriteLine($"world {world,4} bot {bot,4}  {report.Outcome,-8} {Planning.BomReport.Time(report.GameSeconds),9} game  {report.WallSeconds,6:0.0}s wall"
                        + (report.Outcome is RunOutcome.Stalled or RunOutcome.Unwinnable ? $"  ({report.Blocker})" : ""));
                }
                else
                {
                    int percent = done * 100 / pairs.Count;
                    if (percent >= lastPercent + 5 || done == pairs.Count)
                    {
                        lastPercent = percent - percent % 5;
                        console.WriteLine($"{done}/{pairs.Count} runs ({percent}%), {watch.Elapsed.TotalSeconds:0}s");
                    }
                }
            }
        });
        Summary summary = Summary.Of(options.Label, options.GoalName, commit, reports);
        File.WriteAllText(Path.Combine(options.OutDir, "summary.json"), JsonSerializer.Serialize(summary, Json));
        File.WriteAllText(Path.Combine(options.OutDir, "summary.md"), summary.Markdown());
        console.WriteLine(string.Join(", ", summary.Outcomes.Select(pair => $"{pair.Value} {pair.Key}")) + $" in {watch.Elapsed.TotalSeconds:0.0}s");
        console.WriteLine(summary.Wall.Line());
        console.WriteLine($"Summary: {Path.Combine(options.OutDir, "summary.md")}");
        return reports;
    }

    /// <summary>The commit the runs are on, from git when it answers, else "unknown".</summary>
    public static string GitCommit()
    {
        try
        {
            var info = new ProcessStartInfo("git", "rev-parse HEAD")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            using Process? process = Process.Start(info);
            if (process is null)
            {
                return "unknown";
            }
            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(5000);
            return process.ExitCode == 0 && output.Length > 0 ? output : "unknown";
        }
        catch (Exception)
        {
            return "unknown";
        }
    }

    /// <summary>The repo root: the nearest folder up from here holding Telaelus.slnx, else the current folder.</summary>
    public static string RepoRoot()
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
}
