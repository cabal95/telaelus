using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Tests;

public class BotRunTests
{
    private const int World = 1;
    private const float FieldAmount = 5000f;

    /// <summary>The empty map (its HQ in the corner at fine cells 84..93, 2..17, some 30 to 50 fine cells east of the fields) with two forests, a quarry, Copper Ore, Limestone, and Sand, and optionally Iron Ore and Coal.</summary>
    private static Simulation Prepared(bool ironOre = true, bool coal = true)
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.TeleportPlayer(40f, 14f);
        sim.Debug.PlaceField(ResourceType.Wood, 9, 1, FieldAmount);
        sim.Debug.PlaceField(ResourceType.Wood, 9, 6, FieldAmount);
        sim.Debug.PlaceField(ResourceType.Stone, 13, 7, FieldAmount);
        sim.Debug.PlaceField(ResourceType.Sand, 12, 3, FieldAmount);
        if (ironOre)
        {
            sim.Debug.PlaceField(ResourceType.IronOre, 8, 10, FieldAmount);
        }
        sim.Debug.PlaceField(ResourceType.CopperOre, 13, 10, FieldAmount);
        sim.Debug.PlaceField(ResourceType.Limestone, 10, 8, FieldAmount);
        if (coal)
        {
            sim.Debug.PlaceField(ResourceType.Coal, 12, 11, FieldAmount);
        }
        return sim;
    }

    private static RunSpec Spec(string goal, int botSeed = 1, double maxHours = 3)
    {
        return new RunSpec(Goal.Parse(goal), World, botSeed, MaxHours: maxHours);
    }

    [Fact]
    public void IronIsReachedWithinHalfAnHour()
    {
        RunReport report = BotRun.Play(Spec("item:Iron:20"));

        Assert.Equal(RunOutcome.Reached, report.Outcome);
        Assert.True(report.GameSeconds <= 30 * 60, $"took {report.GameSeconds / 60:0.0} minutes");
        Assert.Empty(report.RefusedDetails);
    }

    [Fact]
    public void ARun_EndsInASave_ThatLoadsAsItsFinalWorld()
    {
        Simulation? played = null;
        RunReport report = BotRun.Play(Spec("item:Iron:20") with { Commit = "abc1234" }, () => played = new Simulation(WorldSettings.Generated(World)));

        Assert.Equal(RunOutcome.Reached, report.Outcome);
        Assert.NotNull(report.Save);
        SaveFile read = SaveFormat.Read(SaveFormat.Write(report.Save));
        Simulation loaded = Simulation.FromSave(read.Sim);
        Assert.Equal(played!.Buildings.Count, loaded.Buildings.Count);
        Assert.Equal(played.ExploredCount, loaded.ExploredCount);
        Assert.Equal(played.Player.Position, loaded.Player.Position);
        // The save's play time sums the sim's steps of 1/30 s; the report rounds it to a tenth.
        Assert.Equal(report.GameSeconds, read.Header.PlayTimeSeconds, 0.05);
        Assert.Equal(World, read.Header.Seed);
        Assert.Equal(played.Buildings.Count, read.Header.Buildings);
        Assert.Equal("abc1234", read.Header.GameVersion);
        Assert.Null(read.Presentation);
    }

    [Fact]
    public void TierTwoIsReached()
    {
        RunReport report = BotRun.Play(Spec("tier:2"));

        Assert.True(report.Outcome == RunOutcome.Reached, $"{report.Outcome} at {report.GameSeconds:0} s: {report.Blocker}");
    }

    [Fact]
    public void SandBeyondTheHomeReachIsFetchedByHand_WithoutTurningBackForNearerWants()
    {
        // World 7's only known Sand lies some 87 map cells out, past every hub the HQ can hold, and
        // the Glass Tier 2 needs comes from it before Outposts can be researched. A player that turned
        // back for its nearby Coal loop on every think never reached it and stalled on the Sand Pit.
        RunReport report = BotRun.Play(new RunSpec(Goal.Parse("tier:2"), 7, 1, MaxHours: 4));

        Assert.True(report.Outcome == RunOutcome.Reached, $"{report.Outcome} at {report.GameSeconds:0} s: {report.Blocker}");
    }

    [Fact]
    public void ARunsSnapshots_StepEvery5Minutes_AndTrackTheWoodTakenFromItsFields()
    {
        RunReport report = BotRun.Play(Spec("item:Iron:20"), () => Prepared());

        IReadOnlyList<Snapshot> snapshots = report.Snapshots;
        Assert.Equal(0, snapshots[0].T);
        Assert.Equal(report.GameSeconds, snapshots[^1].T, 0);
        Assert.All(snapshots.Zip(snapshots.Skip(1)).SkipLast(1), pair => Assert.Equal(300, pair.Second.T - pair.First.T));
        // Both forests lie in the HQ's own coverage, untouched at the start.
        Assert.Equal(new double[] { 2, 10000 }, snapshots[0].Fields["hq"]["Wood"]);
        double woodLeft = snapshots[^1].Fields["hq"]["Wood"][1];
        Assert.True(woodLeft < 10000, $"{woodLeft} Wood left");
        Assert.Equal(10000 - woodLeft, snapshots[^1].Gathered["Wood"]);
    }

    [Fact]
    public void ARunIsDeterministicSerialOrParallel()
    {
        RunSpec[] specs =
        {
            Spec("item:Iron:20", 1),
            Spec("item:Iron:20", 2),
            Spec("item:Iron:20", 3)
        };
        string[] serial = specs.Select(spec => Fingerprint(BotRun.Play(spec))).ToArray();
        string[] again = specs.Select(spec => Fingerprint(BotRun.Play(spec))).ToArray();
        var parallel = new string[specs.Length];
        Parallel.For(0, specs.Length, i => parallel[i] = Fingerprint(BotRun.Play(specs[i])));

        Assert.Equal(serial, again);
        Assert.Equal(serial, parallel);
    }

    private static string Fingerprint(RunReport report)
    {
        return $"{report.Outcome} {report.GameSeconds} {report.CommandDigest} {report.CommandCount} "
            + string.Join(";", report.Milestones.Select(m => $"{m.Name}@{m.Seconds}"));
    }

    [Fact]
    public void BotSeedsVaryThePlayButAllFinish()
    {
        List<RunReport> reports = Enumerable.Range(1, 10)
            .AsParallel()
            .Select(seed => BotRun.Play(Spec("item:Steel:50", seed), () => Prepared()))
            .ToList();

        Assert.All(reports, report => Assert.Equal(RunOutcome.Reached, report.Outcome));
        Assert.True(reports.Select(r => r.CommandDigest).Distinct().Count() > 1);
        Assert.True(reports.Select(r => r.GameSeconds).Distinct().Count() > 1);
    }

    [Fact]
    public void AResourceNeverFoundStallsAndNamesItWhenForced()
    {
        RunSpec spec = Spec("item:Quartz:5") with
        {
            Settings = new BotSettings
            {
                MaxExploreRadius = 8,
                // Long enough for the first 20 Iron (for the Stockyard), hauled from fields 30 to 50
                // fine cells from the HQ, so the stall is the search for Quartz.
                StallMinutes = 20
            },
            Force = true
        };

        RunReport report = BotRun.Play(spec, () => Prepared());

        Assert.Equal(RunOutcome.Stalled, report.Outcome);
        Assert.Contains("Quartz", report.Blocker);
        Assert.False(report.PreCheck!.Winnable);
    }

    [Fact]
    public void NoCoalFallsBackToCharcoal()
    {
        RunReport report = BotRun.Play(Spec("item:Iron:10"), () => Prepared(coal: false));

        Assert.Equal(RunOutcome.Reached, report.Outcome);
        Assert.Contains(report.Milestones, m => m.Name == "Coal to Charcoal");
        Assert.Contains("Charcoal", report.Preferences);
    }

    [Fact]
    public void CoalAtHandNeedsNoFallback()
    {
        RunReport report = BotRun.Play(Spec("item:Iron:10"), () => Prepared());

        Assert.Null(report.Crash);
        Assert.Equal(RunOutcome.Reached, report.Outcome);
        Assert.DoesNotContain(report.Milestones, m => m.Name.EndsWith(" to Charcoal"));
    }

    [Fact]
    public void AResourceNoChoiceReplacesStillBlocksWhenForced()
    {
        RunSpec spec = Spec("item:Iron:10") with
        {
            Settings = new BotSettings
            {
                StallMinutes = 10
            },
            Force = true
        };

        RunReport report = BotRun.Play(spec, () => Prepared(ironOre: false));

        Assert.Equal(RunOutcome.Stalled, report.Outcome);
        Assert.Contains("Iron Ore", report.Blocker);
        Assert.StartsWith("Iron Ore: need ", report.PreCheck!.Blocker);
        Assert.DoesNotContain(report.Milestones, m => m.Name.EndsWith(" to Charcoal"));
    }
}
