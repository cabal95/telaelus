using System;
using System.Collections.Generic;
using System.Linq;

namespace Telaelus.Sim.Space.Ai;

/// <summary>
/// The numbers an AI ship fights by, each named so a tool can change it for one ship (the arena's
/// <c>--set</c>). Every ship starts with <see cref="Default"/>, whose values are the constants the
/// pilot, gunner, and fight geometry document; a changed copy is made with <c>with</c>. Not saved:
/// only the arena sets anything else.
/// </summary>
public sealed record AiSettings
{
    public static readonly AiSettings Default = new();

    /// <summary>The gunner's largest aim error (degrees).</summary>
    public float AimErrorDegrees { get; init; } = AiGunner.AimErrorDegrees;

    /// <summary>How near the aimed point the nose must be to fire (degrees).</summary>
    public float FireConeDegrees { get; init; } = AiGunner.FireConeDegrees;

    /// <summary>How long one aim error holds (s).</summary>
    public double AimErrorSeconds { get; init; } = AiGunner.AimErrorSeconds;

    /// <summary>The least speed asked for in a fight (m/s).</summary>
    public float CombatSpeed { get; init; } = AiPilot.CombatSpeed;

    /// <summary>How far behind the target's tail Pursue keeps station (m).</summary>
    public float PursueDistance { get; init; } = AiPilot.PursueDistance;

    /// <summary>How far to the side SetUp passes the target (m).</summary>
    public float PassOffset { get; init; } = AiPilot.PassOffset;

    /// <summary>The jink's strafe, 0 to 1.</summary>
    public float JinkStrength { get; init; } = AiPilot.JinkStrength;

    /// <summary>How long one jink holds (s).</summary>
    public double JinkSeconds { get; init; } = AiPilot.JinkSeconds;

    /// <summary>How long a situation holds before it may change (s).</summary>
    public double CommitSeconds { get; init; } = FightGeometry.CommitSeconds;

    /// <summary>Below this share of its hull an armed ship flees.</summary>
    public float FleeHullShare { get; init; } = PatrolTree.FleeHullShare;

    /// <summary>A target this near the nose (degrees), in range, is chased by lead pursuit.</summary>
    public float LeadPursuitNose { get; init; } = AiPilot.LeadPursuitNose;

    /// <summary>Above the combat speed, the most the desired velocity turns from the current one (degrees).</summary>
    public float MaxTurnPerGoal { get; init; } = AiPilot.MaxTurnPerGoal;

    /// <summary>The speed a ship slows to, to tighten a turning fight (m/s).</summary>
    public float TurnSpeed { get; init; } = AiPilot.TurnSpeed;

    /// <summary>How long the pull out of the plane lasts (s).</summary>
    public double PullSeconds { get; init; } = AiPilot.PullSeconds;

    /// <summary>Nearer than this a pursuer drifts back (m).</summary>
    public float MinRange { get; init; } = AiPilot.MinRange;

    /// <summary>The gunner holds fire past this (m).</summary>
    public float GunRange { get; init; } = AiGunner.GunRange;

    /// <summary>How long a break turn lasts before it reverses (s).</summary>
    public double BreakSeconds { get; init; } = AiPilot.BreakSeconds;

    /// <summary>How far apart wingmates keep in a fight (m).</summary>
    public float Separation { get; init; } = AiPilot.Separation;

    /// <summary>The window over which an attacking ship judges its progress (s).</summary>
    public double StuckSeconds { get; init; } = AiSenses.StuckSeconds;

    /// <summary>How near the target the nose must be to count as progress (degrees).</summary>
    public float StuckNose { get; init; } = AiSenses.StuckNose;

    /// <summary>The share of the ship's turn rate the pilot asks for in a fight, outside a hard break or a tightening turn.</summary>
    public float TurnEffort { get; init; } = AiPilot.TurnEffort;

    /// <summary>The longest a hard break at the full turn rate lasts (s); 0 never breaks hard.</summary>
    public double HardBreakSeconds { get; init; } = AiPilot.HardBreakSeconds;

    /// <summary>After a hard break, how long before the next may start (s).</summary>
    public double HardBreakCooldown { get; init; } = AiPilot.HardBreakCooldown;

    /// <summary>How long an evading ship flies near straight between breaks (s).</summary>
    public double ExtendSeconds { get; init; } = AiPilot.ExtendSeconds;

    /// <summary>How late the pilot and gunner see the target's velocity change (s); 0 sees it at once (the arena's human-like pursuer uses 0.25).</summary>
    public float ReactionSeconds { get; init; }

    /// <summary>Whether aiming feeds the lead's own turn forward (1) or only closes the angle (0), as a player must.</summary>
    public float AimFeedForward { get; init; } = 1f;

    /// <summary>
    /// The arena's stand-in for a player (`--teams chase`): a quarter second late to see a turn,
    /// 70% of the turn rate at most, and no lead turn fed forward.
    /// </summary>
    public static readonly AiSettings Pursuer = new()
    {
        ReactionSeconds = 0.25f,
        TurnEffort = 0.7f
    };

    /// <summary>A setting by the name a tool knows it by.</summary>
    public sealed record Named(string Name, string About, Func<AiSettings, double> Get, Func<AiSettings, double, AiSettings> Set);

    /// <summary>Every setting a tool can change, by name.</summary>
    public static readonly IReadOnlyList<Named> All = new Named[]
    {
        new("aimError", "the gunner's largest aim error (degrees)", s => s.AimErrorDegrees, (s, v) => s with { AimErrorDegrees = (float)v }),
        new("fireCone", "how near the aimed point the nose must be to fire (degrees)", s => s.FireConeDegrees, (s, v) => s with { FireConeDegrees = (float)v }),
        new("aimSeconds", "how long one aim error holds (s)", s => s.AimErrorSeconds, (s, v) => s with { AimErrorSeconds = v }),
        new("combatSpeed", "the least speed asked for in a fight (m/s)", s => s.CombatSpeed, (s, v) => s with { CombatSpeed = (float)v }),
        new("standoff", "how far behind the target's tail Pursue keeps station (m)", s => s.PursueDistance, (s, v) => s with { PursueDistance = (float)v }),
        new("passOffset", "how far to the side SetUp passes the target (m)", s => s.PassOffset, (s, v) => s with { PassOffset = (float)v }),
        new("jink", "the jink's strafe, 0 to 1", s => s.JinkStrength, (s, v) => s with { JinkStrength = (float)v }),
        new("jinkSeconds", "how long one jink holds (s)", s => s.JinkSeconds, (s, v) => s with { JinkSeconds = v }),
        new("commitSeconds", "how long a situation holds before it may change (s)", s => s.CommitSeconds, (s, v) => s with { CommitSeconds = v }),
        new("fleeHull", "the share of its hull below which an armed ship flees", s => s.FleeHullShare, (s, v) => s with { FleeHullShare = (float)v }),
        new("leadNose", "how near the nose a target must be for lead pursuit (degrees)", s => s.LeadPursuitNose, (s, v) => s with { LeadPursuitNose = (float)v }),
        new("maxTurn", "above the combat speed, the most the desired velocity turns from the current (degrees)", s => s.MaxTurnPerGoal, (s, v) => s with { MaxTurnPerGoal = (float)v }),
        new("turnSpeed", "the speed a ship slows to, to tighten a turning fight (m/s)", s => s.TurnSpeed, (s, v) => s with { TurnSpeed = (float)v }),
        new("pullSeconds", "how long the pull out of the plane lasts (s)", s => s.PullSeconds, (s, v) => s with { PullSeconds = v }),
        new("minRange", "nearer than this a pursuer drifts back (m)", s => s.MinRange, (s, v) => s with { MinRange = (float)v }),
        new("gunRange", "the gunner holds fire past this (m)", s => s.GunRange, (s, v) => s with { GunRange = (float)v }),
        new("breakSeconds", "how long a break turn lasts before it reverses (s)", s => s.BreakSeconds, (s, v) => s with { BreakSeconds = v }),
        new("separation", "how far apart wingmates keep in a fight (m)", s => s.Separation, (s, v) => s with { Separation = (float)v }),
        new("turnEffort", "the share of the turn rate asked for in a fight, outside a hard break or tightening", s => s.TurnEffort, (s, v) => s with { TurnEffort = (float)v }),
        new("hardBreakSeconds", "the longest a hard break at the full turn rate lasts (s; 0 never)", s => s.HardBreakSeconds, (s, v) => s with { HardBreakSeconds = v }),
        new("hardBreakCooldown", "after a hard break, how long before the next (s)", s => s.HardBreakCooldown, (s, v) => s with { HardBreakCooldown = v }),
        new("extendSeconds", "how long an evading ship flies near straight between breaks (s)", s => s.ExtendSeconds, (s, v) => s with { ExtendSeconds = v }),
        new("reaction", "how late the target's velocity change is seen (s)", s => s.ReactionSeconds, (s, v) => s with { ReactionSeconds = (float)v }),
        new("feedForward", "whether aiming feeds the lead's turn forward (1) or not (0)", s => s.AimFeedForward, (s, v) => s with { AimFeedForward = (float)v }),
        new("stuckSeconds", "the window over which an attacking ship judges its progress (s)", s => s.StuckSeconds, (s, v) => s with { StuckSeconds = v }),
        new("stuckNose", "how near the target the nose must be to count as progress (degrees)", s => s.StuckNose, (s, v) => s with { StuckNose = (float)v })
    };

    /// <summary>How far a ship's personality moves each of its numbers from the base (a share either way).</summary>
    public const float PersonalityBand = 0.15f;

    /// <summary>
    /// A ship's own numbers: the aim error, standoff, commit time, jink, break time, turn speed,
    /// progress window, least range, turn effort, and extension each moved by up to <see cref="PersonalityBand"/> either
    /// way, drawn from its own stream (so two pilots never fight tick for tick alike, and a seed
    /// always gives the same pilot).
    /// </summary>
    public AiSettings WithPersonality(AiRandom random)
    {
        float Scale() => 1f + PersonalityBand * random.NextSigned();
        return this with
        {
            AimErrorDegrees = AimErrorDegrees * Scale(),
            PursueDistance = PursueDistance * Scale(),
            CommitSeconds = CommitSeconds * Scale(),
            JinkStrength = JinkStrength * Scale(),
            JinkSeconds = JinkSeconds * Scale(),
            BreakSeconds = BreakSeconds * Scale(),
            TurnSpeed = TurnSpeed * Scale(),
            StuckSeconds = StuckSeconds * Scale(),
            MinRange = MinRange * Scale(),
            TurnEffort = TurnEffort * Scale(),
            ExtendSeconds = ExtendSeconds * Scale()
        };
    }

    /// <summary>The stream a ship's personality is drawn from: its own seed's, kept apart from the blackboard's, so drawing it moves nothing else.</summary>
    public static AiRandom PersonalityStream(ulong shipSeed) => new(shipSeed ^ 0xA0761D6478BD642FUL);

    /// <summary>This with one named setting changed; throws on a name it does not know.</summary>
    public AiSettings With(string name, double value)
    {
        Named? named = All.FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase));
        if (named is null)
        {
            throw new ArgumentException($"Unknown AI setting \"{name}\". Known: {string.Join(", ", All.Select(n => n.Name))}.");
        }
        return named.Set(this, value);
    }
}
