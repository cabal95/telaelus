using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

/// <summary>The player's committed tasks: how they start, what ends them, and the marks a failed one leaves.</summary>
public class TaskTests
{
    private static readonly Lazy<RunReport> World13 = new(() => BotRun.Play(new RunSpec(Goal.Parse("tier:2"), 13, 1, MaxHours: 4)));

    private static readonly string[] Reasons = { "done", "no progress", "time limit", "emergency", "work" };

    [Fact]
    public void AHarvest_TakesTheFieldNearestThePlayer_NotTheHq()
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.PlaceField(ResourceType.Wood, 9, 1, 5000f);
        ResourceField far = sim.Debug.PlaceField(ResourceType.Wood, 21, 21, 5000f);
        sim.Debug.PlaceField(ResourceType.Stone, 13, 7, 5000f);
        sim.Debug.TeleportPlayer(86f, 86f);
        var context = new BotContext(sim, new RunRecorder() { Log = new List<string>() }, new BotSettings(), new BotRandom(1));
        var bot = new PlannerBot(Goal.Parse("item:Iron:20"), context);

        context.ActionsLeft = context.Settings.ActionsPerThink;
        bot.Think(context);

        Assert.Equal($"Harvest Wood #{far.Id}", bot.Task);
    }

    [Fact]
    public void AnExploreWithNoFrontierLeft_EndsPrevented_AndMarksItsWayFailed()
    {
        var spec = new RunSpec(Goal.Parse("item:Quartz:5"), 1, 1, MaxHours: 3)
        {
            Settings = new BotSettings
            {
                MaxExploreRadius = 8,
                StallMinutes = 20
            },
            Force = true
        };

        RunReport report = BotRun.Play(spec, () =>
        {
            var sim = new Simulation(WorldSettings.Empty);
            sim.Debug.PlaceField(ResourceType.Wood, 9, 1, 5000f);
            sim.Debug.PlaceField(ResourceType.Stone, 13, 7, 5000f);
            sim.Debug.PlaceField(ResourceType.IronOre, 8, 10, 5000f);
            sim.Debug.PlaceField(ResourceType.Coal, 16, 4, 5000f);
            return sim;
        });

        Assert.Contains(report.Tasks, line => line.Task == "Explore for Quartz" && line.Ended == "prevented: no frontier");
        Assert.Contains(report.Snapshots, snapshot => snapshot.Failed.ContainsKey("explore Quartz"));
    }

    [Fact]
    public void World13_TasksEndOnlyForTheirReasons_WanderCovers1500Cells_AndEmergenciesHandBack()
    {
        RunReport report = World13.Value;
        List<TaskLine> lines = report.Tasks.ToList();

        Assert.Equal(RunOutcome.Reached, report.Outcome);
        Assert.All(lines.Where(line => line.Ended is not null), line =>
            Assert.True(Reasons.Contains(line.Ended) || line.Ended!.StartsWith("prevented: ", StringComparison.Ordinal), $"{line.Task} ended '{line.Ended}' at {line.T}"));

        // A Wander done has explored its 1,500 cells since it started.
        List<(TaskLine Start, TaskLine End)> wanders = lines
            .Select((line, i) => (line, i))
            .Where(pair => pair.line.Task == "Wander" && pair.line.Ended == "done")
            .Select(pair => (lines.Take(pair.i).Last(start => start.Task == "Wander" && start.Ended is null), pair.line))
            .ToList();
        Assert.NotEmpty(wanders);
        Assert.All(wanders, wander => Assert.True(wander.End.Explored - wander.Start.Explored >= 1500,
            $"Wander from {wander.Start.T} to {wander.End.T} explored {wander.End.Explored - wander.Start.Explored} cells"));

        // A Wander gives way to work, never to a harvest that is only filler.
        Assert.All(lines.Select((line, i) => (line, i)).Where(pair => pair.line.Task == "Wander" && pair.line.Ended == "work"), pair =>
            Assert.DoesNotContain("nothing else to do", lines[pair.i + 1].For));

        // A task an emergency ended hands the player to a Collect, and the Harvest it stopped comes back after.
        List<int> emergencies = lines.Select((line, i) => (line, i)).Where(pair => pair.line.Ended == "emergency").Select(pair => pair.i).ToList();
        Assert.NotEmpty(emergencies);
        Assert.All(emergencies, i => Assert.StartsWith("Collect", lines[i + 1].Task));
        Assert.Contains(emergencies, i => lines.Skip(i + 2).FirstOrDefault(line => line.Ended is null)?.For == lines[i].For);
    }
}
