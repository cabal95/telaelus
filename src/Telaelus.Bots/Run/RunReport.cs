using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using Telaelus.Bots.Bot;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Run;

/// <summary>How a run ended.</summary>
public enum RunOutcome
{
    Reached,
    Stalled,
    Timeout,
    Crashed,
    Unwinnable
}

/// <summary>Something first reached, at game seconds: a discovery, a building, a project, a tier, a fallback, the goal.</summary>
public sealed record Milestone(string Name, double Seconds, string? Detail = null);

/// <summary>One capacity type's measures over a run.</summary>
public sealed record CapacityMetrics(
    string Type,
    double BrownoutSeconds,
    double BlackoutSeconds,
    int ShortfallsSupplyFell,
    int ShortfallsDemandRose,
    int Sheds,
    double SwitchedOffBuildingSeconds,
    int ProvidersForShortfall,
    int ProvidersForHeadroom);

/// <summary>One resource's storage measures: seconds a step waited on room for its batch, and seconds full with nothing waiting.</summary>
public sealed record StorageMetrics(string Resource, double BlockedSeconds, double PlentySeconds);

/// <summary>Game seconds the player spent on each kind of activity.</summary>
public sealed record PlayerTime(double Walking, double Harvesting, double Collecting, double Standing);

/// <summary>One run's full report: what it was, how it ended, and the metrics (see the Bots blueprint).</summary>
public sealed record RunReport(
    string Label,
    string Goal,
    int WorldSeed,
    int BotSeed,
    string Commit,
    RunOutcome Outcome,
    double GameSeconds,
    double WallSeconds,
    string? Blocker,
    string? Crash,
    BotSettings Settings,
    int Progress,
    int PlanSteps,
    IReadOnlyList<Milestone> Milestones,
    IReadOnlyList<string> Preferences,
    IReadOnlyList<CapacityMetrics> Capacity,
    IReadOnlyList<StorageMetrics> Storage,
    IReadOnlyDictionary<string, int> StoresBuilt,
    IReadOnlyDictionary<string, double> Idle,
    PlayerTime Player,
    ExplorationMetrics? Exploration,
    IReadOnlyDictionary<string, int> Commands,
    IReadOnlyDictionary<string, int> Refused,
    IReadOnlyList<string> RefusedDetails,
    string CommandDigest,
    int CommandCount,
    PreCheckResult? PreCheck,
    int Bridges,
    int BridgeTiles)
{
    /// <summary>The run's snapshots, every few game minutes and at the end; written to their own file, not the report.</summary>
    [JsonIgnore]
    public IReadOnlyList<Snapshot> Snapshots { get; init; } = Array.Empty<Snapshot>();

    /// <summary>Each change of the player's task; written to its own file, not the report.</summary>
    [JsonIgnore]
    public IReadOnlyList<TaskLine> Tasks { get; init; } = Array.Empty<TaskLine>();

    /// <summary>The world the run ended with, as a save the game can load; none when no sim was readable. Written to its own file.</summary>
    [JsonIgnore]
    public SaveFile? Save { get; init; }

    /// <summary>The bot's placement searches by building, purpose, and outcome, costliest first (the seconds vary run to run).</summary>
    public IReadOnlyList<SearchRow> SpotSearches { get; init; } = Array.Empty<SearchRow>();

    /// <summary>The planet whose rules made the world.</summary>
    public string Planet { get; init; } = "Starter";

    /// <summary>Wall seconds in each pass of the bot's thinks, by pass name (varies run to run).</summary>
    public SortedDictionary<string, double> WallPassSeconds { get; init; } = new();

    /// <summary>Wall seconds in the bot's thinks (varies run to run, unlike the rest of the report).</summary>
    public double WallThinkSeconds { get; init; }

    /// <summary>Wall seconds stepping the sim.</summary>
    public double WallSimSeconds { get; init; }

    /// <summary>Wall seconds taking and writing snapshots and the task log.</summary>
    public double WallSnapshotSeconds { get; init; }
}
