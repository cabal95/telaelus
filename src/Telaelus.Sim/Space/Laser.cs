using Godot;

namespace Telaelus.Sim.Space;

/// <summary>
/// The forward laser every armed ship carries (space.md, "The laser"): bolts of light that need no
/// ammunition, fuel, or power.
/// </summary>
public static class Laser
{
    /// <summary>A bolt's speed relative to the ship that fired it (m/s).</summary>
    public const float BoltSpeed = 2000f;

    /// <summary>Bolts a second while the trigger is held.</summary>
    public const float ShotsPerSecond = 4f;

    /// <summary>The time between two bolts (s).</summary>
    public const double ShotInterval = 1.0 / ShotsPerSecond;

    /// <summary>How far a bolt flies, relative to its ship, before it is gone (m).</summary>
    public const float Range = 3000f;

    /// <summary>How long a bolt lives (s): the range at the bolt speed.</summary>
    public const double BoltSeconds = Range / BoltSpeed;

    /// <summary>The hull a bolt costs the ship it hits.</summary>
    public const float Damage = 3f;

    /// <summary>How far ahead of the wing's leading edge a gun's muzzle is (m).</summary>
    public const float MuzzleGap = 1f;

    /// <summary>Where the two guns' bolts cross the line of the nose with no target (m).</summary>
    public const float DefaultConvergence = 600f;

    /// <summary>The nearest the guns converge (m): a target nearer than this is met by bolts still closing.</summary>
    public const float NearestConvergence = 50f;

    /// <summary>The player's target (the lead marker's, and where the guns converge): an AI ship within this of the nose (degrees) and within <see cref="Range"/>.</summary>
    public const float TargetCone = 30f;

    /// <summary>The most a gun swings from the nose to aim down the player's aim line (degrees).</summary>
    public const float GunSwing = 10f;
}

/// <summary>
/// A bolt in flight. It has no physics body: each tick it moves and a ray cast from where it was to
/// where it is finds the first thing it passed through. Bolts are not saved.
/// </summary>
public sealed class Bolt
{
    /// <summary>Counts up from 1 for each bolt fired, so the views can tell a new one.</summary>
    public long Id { get; init; }

    /// <summary>Who fired it, as a target id (<see cref="Ai.Blackboard.PlayerTarget"/>, or an AI ship's id plus one).</summary>
    public int Owner { get; init; }

    public SpacePos Position { get; internal set; }

    /// <summary>Where it was before the last step, for drawing between ticks; at the muzzle when fired.</summary>
    public SpacePos PreviousPosition { get; internal set; }

    public Vector3 Velocity { get; init; }

    /// <summary>The gun it left: -1 the left wing's, 1 the right's.</summary>
    public int Side { get; init; }

    /// <summary>The system clock (s) it is gone at.</summary>
    public double ExpiresAt { get; init; }
}

/// <summary>What happened, for the views' flashes and sparks.</summary>
public enum SpaceEffectKind
{
    /// <summary>A bolt left a muzzle.</summary>
    Shot,

    /// <summary>A bolt struck something: a ship, a rock, or a planet.</summary>
    Hit,

    /// <summary>An AI ship broke apart.</summary>
    Destroyed
}

/// <summary>
/// One effect: its kind, where, who caused it (a target id), and what it struck (a target id, or
/// <see cref="Ai.Blackboard.NoTarget"/> for a rock or planet). <see cref="Seq"/> counts up, so a view
/// takes each once however many steps a frame ran.
/// </summary>
public readonly record struct SpaceEffect(long Seq, SpaceEffectKind Kind, SpacePos Position, int Owner, int Struck, string ShipName);
