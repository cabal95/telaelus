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
        new("maxTurn", "above the combat speed, the most the desired velocity turns from the current (degrees)", s => s.MaxTurnPerGoal, (s, v) => s with { MaxTurnPerGoal = (float)v })
    };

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
