using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

/// <summary>The task log, the snapshots' plan and wait fields, the wall times, and <see cref="Compare"/>.</summary>
public class DiagnosticsTests
{
    private static Simulation Prepared()
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.TeleportPlayer(40f, 14f);
        sim.Debug.PlaceField(ResourceType.Wood, 9, 1, 5000f);
        sim.Debug.PlaceField(ResourceType.Wood, 9, 6, 5000f);
        sim.Debug.PlaceField(ResourceType.Stone, 13, 7, 5000f);
        sim.Debug.PlaceField(ResourceType.IronOre, 8, 10, 5000f);
        sim.Debug.PlaceField(ResourceType.Coal, 16, 4, 5000f);
        return sim;
    }

    private static RunReport Iron(double snapshotMinutes = 5)
    {
        var spec = new RunSpec(Goal.Parse("item:Iron:20"), 1, 1, MaxHours: 3)
        {
            SnapshotMinutes = snapshotMinutes
        };
        return BotRun.Play(spec, Prepared);
    }

    [Fact]
    public void TheTaskLog_WritesALineOnlyWhenTheTaskChanges_EachWithItsPurposeAndClaimer()
    {
        RunReport report = Iron();

        Assert.Equal(RunOutcome.Reached, report.Outcome);
        Assert.NotEmpty(report.Tasks);
        Assert.Equal(0, report.Tasks[0].T);
        List<TaskLine> starts = report.Tasks.Where(line => line.Ended is null).ToList();
        Assert.All(starts.Zip(starts.Skip(1)), pair =>
            Assert.False(pair.First.Task == pair.Second.Task && pair.First.For == pair.Second.For && pair.First.T == pair.Second.T,
                $"repeated {pair.Second.Task} at {pair.Second.T}"));
        Assert.All(report.Tasks.Where(line => line.Task != "Idle"), line =>
        {
            Assert.False(string.IsNullOrEmpty(line.For), $"{line.Task} at {line.T} has no purpose");
            Assert.False(string.IsNullOrEmpty(line.By), $"{line.Task} at {line.T} has no claimer");
        });
        Assert.Contains(report.Tasks, line => line.Task.StartsWith("Harvest Wood", StringComparison.Ordinal) && line.For!.StartsWith("harvest Wood", StringComparison.Ordinal));
    }

    [Fact]
    public void Snapshots_CarryThePlan_TheWants_TheStep_TheNearestFields_AndCommandsByType()
    {
        RunReport report = Iron();

        Snapshot first = report.Snapshots[0];
        Assert.NotNull(first.Plan);
        Assert.Empty(first.Plan!.Made);
        Assert.NotEmpty(first.Wants);
        // Iron Ore's one field lies some 61 map cells from the HQ, within its reach.
        object[] iron = first.Nearest["Iron Ore"];
        Assert.InRange((double)iron[0], 55, 65);
        Assert.Equal(true, iron[1]);
        Assert.Contains(report.Snapshots, s => s.Waiting is not null && s.Waiting.Batch.Count > 0);
        var placed = report.Snapshots.SelectMany(s => s.Commands.Keys).Where(k => k.StartsWith("place ", StringComparison.Ordinal)).ToHashSet();
        Assert.Contains("place Mine", placed);
        Assert.Contains("place Smelter", placed);
    }

    [Fact]
    public void TheSnapshotInterval_FollowsTheRunsMinutes()
    {
        RunReport report = Iron(snapshotMinutes: 1);

        IReadOnlyList<Snapshot> snapshots = report.Snapshots;
        Assert.All(snapshots.Zip(snapshots.Skip(1)).SkipLast(1), pair => Assert.Equal(60, pair.Second.T - pair.First.T));
    }

    [Fact]
    public void ARunReport_TimesItsThinks_ItsSim_AndItsSnapshots()
    {
        RunReport report = Iron();

        Assert.True(report.WallThinkSeconds > 0);
        Assert.True(report.WallSimSeconds > 0);
        Assert.True(report.WallSnapshotSeconds > 0);
    }

    [Fact]
    public void WallTimes_ReadAsOneLineWithShares()
    {
        Assert.Equal("Wall time: think 80.0s (80%), sim 15.0s (15%), snapshots 5.0s (5%)",
            new WallTimes(80, 15, 5).Line().Replace(" ", " ").Replace(" %", "%"));
    }

    [Fact]
    public void Compare_SetsTwoBatchesSideBySide()
    {
        string root = Path.Combine(Path.GetTempPath(), $"compare-{Guid.NewGuid():N}");
        try
        {
            string baseline = Batch(root, "a", (1, "Reached", 10, 1, 2), (2, "Timeout", 30, 2, 20), (3, "Reached", 12, 0, 3));
            string run = Batch(root, "b", (1, "Reached", 11, 1, 2), (2, "Reached", 25, 1, 2), (4, "Reached", 9, 0, 1));

            string md = Compare.Markdown(baseline, run);

            Assert.Contains("| 1-1 | Reached 10.0 h | Reached 11.0 h | +1.0 h | 1.0 h to 1.0 h |", md);
            Assert.Contains("| 2-1 | Timeout 30.0 h | Reached 25.0 h | -5.0 h | 2.0 h to 1.0 h |", md);
            Assert.Contains("| Outcomes | 1 Reached, 1 Timeout | 2 Reached |", md);
            Assert.Contains("| Total game time | 40.0 h | 36.0 h |", md);
            Assert.Contains("| Median | 20.0 h | 18.0 h |", md);
            Assert.Contains("- 2-1: Tier 2 20.0 h to 2.0 h", md);
            Assert.DoesNotContain("- 1-1:", md);
            Assert.Contains("- 3-1 (baseline only)", md);
            Assert.Contains("- 4-1 (run only)", md);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Compare_JudgesAChangeOnTheMeanOverBotSeeds_PerWorldAndPaired()
    {
        string root = Path.Combine(Path.GetTempPath(), $"compare-{Guid.NewGuid():N}");
        try
        {
            string baseline = Batch(root, "a", new[]
            {
                (1, 1, "Reached", 10.0, "x"),
                (1, 2, "Reached", 14.0, "y"),
                (2, 1, "Reached", 8.0, "z"),
                (2, 2, "Reached", 8.0, "w")
            });
            string run = Batch(root, "b", new[]
            {
                (1, 1, "Reached", 11.0, "x2"),
                (1, 2, "Reached", 9.0, "y2"),
                (2, 1, "Reached", 8.0, "z"),
                (2, 2, "Timeout", 30.0, "w2")
            });

            string md = Compare.Markdown(baseline, run);

            // Reached in both: +1, -5 and 0, a mean of -1.33 h with a standard error of 1.86 h.
            Assert.Contains("Over the 3 runs that reached the goal in both: -1.33 h per run ± 1.86 h (standard error), 1 faster, 1 slower. 1 of 4 runs played exactly as before (same commands).", md);
            Assert.Contains("| 1 | 2 | 12.0 h | 10.0 h | -2.0 h |  |", md);
            Assert.Contains("| 2 | 2 | 8.0 h | 19.0 h | +11.0 h | 0 to 1 |", md);
            Assert.Contains("- 2-2: Reached 8.0 h to Timeout 30.0 h", md);
            Assert.Contains("| Think time | 40 s | 40 s |", md);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static string Batch(string root, string name, params (int World, string Outcome, double Hours, double Blackout, double Tier2)[] runs)
    {
        string dir = Path.Combine(root, name);
        Directory.CreateDirectory(Path.Combine(dir, "runs"));
        foreach ((int world, string outcome, double hours, double blackout, double tier2) in runs)
        {
            File.WriteAllText(Path.Combine(dir, "runs", $"{world}-1.json"), $$"""
                {
                  "WorldSeed": {{world}},
                  "BotSeed": 1,
                  "Outcome": "{{outcome}}",
                  "GameSeconds": {{hours * 3600}},
                  "Capacity": [ { "Type": "Power", "BlackoutSeconds": {{blackout * 3600}} } ],
                  "Milestones": [ { "Name": "Tier 2", "Seconds": {{tier2 * 3600}} } ]
                }
                """);
        }
        return dir;
    }

    /// <summary>A batch of runs with bot seeds, each with 10 s of think time and a command digest.</summary>
    private static string Batch(string root, string name, (int World, int Bot, string Outcome, double Hours, string Digest)[] runs)
    {
        string dir = Path.Combine(root, name);
        Directory.CreateDirectory(Path.Combine(dir, "runs"));
        foreach ((int world, int bot, string outcome, double hours, string digest) in runs)
        {
            File.WriteAllText(Path.Combine(dir, "runs", $"{world}-{bot}.json"), $$"""
                {
                  "WorldSeed": {{world}},
                  "BotSeed": {{bot}},
                  "Outcome": "{{outcome}}",
                  "GameSeconds": {{hours * 3600}},
                  "WallThinkSeconds": 10,
                  "CommandDigest": "{{digest}}",
                  "Capacity": [ { "Type": "Power", "BlackoutSeconds": 0 } ],
                  "Milestones": []
                }
                """);
        }
        return dir;
    }
}
