using System.Collections.Generic;
using Telaelus.Bots.Bot;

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

/// <summary>One timeline sample (with --timeline), every 60 game seconds.</summary>
public sealed record TimelineSample(
    double Seconds,
    int Tier,
    int Progress,
    IReadOnlyDictionary<string, double> Stockpile,
    IReadOnlyDictionary<string, int> Buildings,
    IReadOnlyDictionary<string, double[]> Capacity);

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
    IReadOnlyList<TimelineSample>? Timeline,
    PreCheckResult? PreCheck,
    int Bridges,
    int BridgeTiles);
