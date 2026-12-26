using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Run;

/// <summary>What one run plays: the goal, the seeds, the limits, and the label it is filed under.</summary>
public sealed record RunSpec(
    Goal Goal,
    int WorldSeed,
    int BotSeed,
    string Label = "run",
    double MaxHours = 10,
    string Commit = "unknown")
{
    public BotSettings Settings { get; init; } = new();

    /// <summary>The planet whose rules make the world.</summary>
    public PlanetDef Planet { get; init; } = PlanetDefs.Starter;

    /// <summary>Plays the run even when the pre-check finds the goal cannot be met.</summary>
    public bool Force { get; init; }

    /// <summary>Game minutes between snapshots.</summary>
    public double SnapshotMinutes { get; init; } = 5;
}

/// <summary>
/// One run: makes the world, then steps it at the game's fixed step, calling the bot every think,
/// until the goal is met (Reached), the plan stops moving (Stalled), time runs out (Timeout), or
/// something throws (Crashed). First the pre-check reads a copy of the world; unless forced, a goal
/// it cannot meet ends the run at once (Unwinnable).
/// </summary>
public static class BotRun
{
    public const double StepSeconds = 1.0 / 30.0;

    /// <summary>The sim as a save, its header filled as the game fills it, with the run's commit for the game version and no presentation part.</summary>
    public static SaveFile SaveOf(Simulation sim, RunSpec spec, double gameSeconds)
    {
        return new SaveFile
        {
            Header = new SaveHeader
            {
                SaveVersion = SaveFormat.Version,
                GameVersion = spec.Commit,
                SavedAt = DateTime.Now.ToString("s", System.Globalization.CultureInfo.InvariantCulture),
                PlayTimeSeconds = gameSeconds,
                Seed = sim.World.Seed,
                ShipsLaunched = sim.ShipsLaunched,
                Buildings = sim.Buildings.Count
            },
            Sim = sim.Save()
        };
    }

    /// <summary>A run on the spec's planet generated from the world seed, as New Game makes it.</summary>
    public static RunReport Play(RunSpec spec)
    {
        return Play(spec, () => new Simulation(WorldSettings.Generated(spec.WorldSeed, spec.Planet)));
    }

    /// <summary>A run on a world the caller makes (tests hand in one prepared with the sim's debug tools).</summary>
    public static RunReport Play(RunSpec spec, Func<Simulation> world)
    {
        var watch = Stopwatch.StartNew();
        var random = new BotRandom(spec.BotSeed);
        BotSettings settings = spec.Settings.Drawn(random);
        var recorder = new RunRecorder();
        var snapshots = new SnapshotTaker();
        var header = new RunHeader(spec.Label, spec.Goal.ToString(), spec.WorldSeed, spec.BotSeed, spec.Commit, settings, spec.Planet.Name);
        PlannerBot? bot = null;
        Simulation? sim = null;
        // The reason held longest since plan progress last moved: the last think's reason alone can be a passing dip.
        var blockerSeconds = new Dictionary<string, double>();
        PreCheckResult? check = null;
        var tasks = new List<TaskLine>();
        var thinkWatch = new Stopwatch();
        var simWatch = new Stopwatch();
        var snapshotWatch = new Stopwatch();
        try
        {
            check = PreCheck.Of(spec.Goal, world, settings.MaxExploreRadius, Planning.InputPreferences.None);
            if (!check.Winnable && !spec.Force)
            {
                return Finish(RunOutcome.Unwinnable, null);
            }
            sim = world();
            var context = new BotContext(sim, recorder, settings, random);
            bot = new PlannerBot(spec.Goal, context);
            int stepsPerThink = Math.Max(1, (int)Math.Round(settings.ThinkSeconds / StepSeconds));
            double limit = spec.MaxHours * 3600;
            double time = 0;
            double nextSnapshot = 0;
            var stall = new StallWatch(settings.StallMinutes * 60);
            int blockersProgress = -1;
            double elapsed = settings.ThinkSeconds;
            while (true)
            {
                context.Time = time;
                context.Elapsed = elapsed;
                recorder.Now = time;
                // Acting as often per game second however long the last interval ran.
                context.ActionsLeft = elapsed == settings.ThinkSeconds
                    ? settings.ActionsPerThink
                    : Math.Max(1, (int)Math.Round(settings.ActionsPerThink * elapsed / settings.ThinkSeconds));
                thinkWatch.Start();
                bot.Think(context);
                thinkWatch.Stop();
                recorder.Sample(sim, elapsed);
                snapshotWatch.Start();
                LogTask(time);
                if (time >= nextSnapshot)
                {
                    snapshots.Take(sim, bot, recorder, time);
                    nextSnapshot += spec.SnapshotMinutes * 60;
                }
                snapshotWatch.Stop();
                if (bot.Progress != blockersProgress)
                {
                    blockersProgress = bot.Progress;
                    blockerSeconds.Clear();
                }
                if (bot.Blocker is string blocker)
                {
                    blockerSeconds[blocker] = blockerSeconds.GetValueOrDefault(blocker) + elapsed;
                }
                simWatch.Start();
                bool walking = sim.Player.Walking;
                elapsed = settings.ThinkSeconds;
                for (int i = 0; i < stepsPerThink; i++)
                {
                    sim.Step(StepSeconds);
                    if (i + 1 < stepsPerThink && time + (i + 1) * StepSeconds >= nextSnapshot - StepSeconds / 2)
                    {
                        // A snapshot falls inside the interval: taken on its own mark, with no think.
                        simWatch.Stop();
                        snapshotWatch.Start();
                        snapshots.Take(sim, bot, recorder, nextSnapshot);
                        nextSnapshot += spec.SnapshotMinutes * 60;
                        snapshotWatch.Stop();
                        simWatch.Start();
                    }
                    if (settings.ThinkWhenIdle && walking && !sim.Player.Walking && i + 1 < stepsPerThink)
                    {
                        // The walk ended: think now rather than stand idle to the end of the interval.
                        elapsed = (i + 1) * StepSeconds;
                        break;
                    }
                }
                simWatch.Stop();
                time += elapsed;
                recorder.Now = time;
                if (spec.Goal.IsMet(sim))
                {
                    recorder.Milestone("Goal met", spec.Goal.ToString());
                    return Finish(RunOutcome.Reached, null);
                }
                float research = sim.ActiveResearch is ResearchProject project ? sim.ResearchProgress(project) : 0f;
                var signals = new RunSignals(bot.Progress, sim.ExploredCount, research, recorder.Builds, bot.Gathered, recorder.LastMilestone);
                if (stall.Stalled(time, signals))
                {
                    return Finish(RunOutcome.Stalled, null);
                }
                if (time >= limit)
                {
                    return Finish(RunOutcome.Timeout, null);
                }
            }
        }
        catch (Exception error)
        {
            return Finish(RunOutcome.Crashed, error.ToString());
        }

        RunReport Finish(RunOutcome outcome, string? crash)
        {
            ExplorationMetrics? exploration = sim is not null && crash is null
                ? Exploration.Measure(sim, recorder.CellsOverTime, recorder.ExploringSeconds)
                : null;
            string? blocker = outcome == RunOutcome.Unwinnable
                ? check?.Blocker
                : LongestBlocker() ?? (outcome == RunOutcome.Stalled ? "unknown" : null);
            snapshotWatch.Start();
            if (sim is not null && snapshots.LastTaken != recorder.Now)
            {
                try
                {
                    snapshots.Take(sim, bot, recorder, recorder.Now);
                }
                catch (Exception) when (crash is not null)
                {
                    // A crashed sim may not be readable; the snapshots so far still tell what led up to it.
                }
            }
            SaveFile? save = null;
            if (sim is not null)
            {
                try
                {
                    save = SaveOf(sim, spec, recorder.Now);
                }
                catch (Exception) when (crash is not null)
                {
                    // A crashed sim may not save; the report still says how it crashed.
                }
            }
            snapshotWatch.Stop();
            return recorder.Build(header, outcome, watch.Elapsed.TotalSeconds, blocker,
                crash, bot?.Progress ?? 0, bot?.PlanSteps ?? 0, bot?.Preferences.Names() ?? Array.Empty<string>(), exploration, check,
                sim?.Bridges ?? Array.Empty<Bridge>()) with
            {
                Snapshots = snapshots.Snapshots,
                Tasks = tasks,
                Save = save,
                SpotSearches = bot?.Searches.Rows() ?? Array.Empty<SearchRow>(),
                WallThinkSeconds = Math.Round(thinkWatch.Elapsed.TotalSeconds, 3),
                WallPassSeconds = new SortedDictionary<string, double>((bot?.PassSeconds ?? new SortedDictionary<string, double>()).ToDictionary(pair => pair.Key, pair => Math.Round(pair.Value, 3))),
                WallSimSeconds = Math.Round(simWatch.Elapsed.TotalSeconds, 3),
                WallSnapshotSeconds = Math.Round(snapshotWatch.Elapsed.TotalSeconds, 3)
            };
        }

        // A line when a task ends, with why, and a line each time the player's task, or what it is for, changes.
        void LogTask(double time)
        {
            Godot.Vector3 player = sim!.Player.Position;
            double[] at = { Math.Round((double)player.X, 1), Math.Round((double)player.Z, 1) };
            if (bot!.Ended is (string endedTask, var endedFor, var endedBy, string why))
            {
                tasks.Add(new TaskLine(Math.Round(time), endedTask, endedFor, endedBy, at, sim.ExploredCount, why));
            }
            string task = bot.Task ?? "Idle";
            if (tasks.Count > 0 && tasks[^1].Ended is null && tasks[^1].Task == task && tasks[^1].For == bot.TaskFor)
            {
                return;
            }
            tasks.Add(new TaskLine(Math.Round(time), task, bot.TaskFor, bot.TaskBy, at, sim.ExploredCount));
        }

        string? LongestBlocker()
        {
            return blockerSeconds.Count == 0
                ? bot?.Blocker
                : blockerSeconds.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).First().Key;
        }
    }
}
