using Godot;

namespace Telaelus.Sim.Space;

/// <summary>A ship type's numbers. Ship types differ in these, never in the flight model.</summary>
public sealed record ShipDef
{
    public required string Name { get; init; }

    /// <summary>The fastest the ship flies, and the throttle's top (m/s).</summary>
    public required float TopSpeed { get; init; }

    /// <summary>
    /// Seconds from rest to <see cref="TopSpeed"/> at full thrust: a ship type's own (a hauler
    /// slow, a fighter quick). Its forward acceleration follows from it.
    /// </summary>
    public required float TopSpeedSeconds { get; init; }

    /// <summary>Thrust along the nose, forward or braking (m/s²): the top speed over the time to reach it.</summary>
    public float ForwardAccel => TopSpeed / TopSpeedSeconds;

    /// <summary>What the cargo hold carries, in Cargo by hold weight.</summary>
    public required float HoldCapacity { get; init; }

    /// <summary>Thrust sideways and up or down (m/s²).</summary>
    public required float SideAccel { get; init; }

    /// <summary>The sideways and vertical speed the strafe controls ask for at full deflection (m/s).</summary>
    public required float StrafeSpeed { get; init; }

    /// <summary>Pitch and yaw rate at full deflection (rad/s).</summary>
    public required float TurnRate { get; init; }

    /// <summary>Roll rate at full deflection (rad/s).</summary>
    public required float RollRate { get; init; }

    /// <summary>How fast a turn rate is reached or stopped (rad/s²).</summary>
    public required float AngularAccel { get; init; }

    /// <summary>Half the hull box's size (m): x across, y up, z along (the nose is -z).</summary>
    public required Vector3 HalfExtents { get; init; }

    /// <summary>How much larger than its model the ship is drawn (1; target practice scales it with its hull box).</summary>
    public float ModelScale { get; init; } = 1f;

    /// <summary>The hull's density (kg/m³).</summary>
    public required float Density { get; init; }

    /// <summary>The pilot's eye in the ship's frame (m), where the cockpit camera sits.</summary>
    public required Vector3 EyePoint { get; init; }

    /// <summary>The right wing's gun, in the ship's frame (m); the left's is its mirror (x negated). The guns fire in turn.</summary>
    public required Vector3 GunPoint { get; init; }

    /// <summary>Seconds for a held throttle control to move the throttle over its whole range.</summary>
    public float ThrottleSweepSeconds { get; init; } = 2f;

    /// <summary>What the tank holds, in Fuel (1 Fuel is 1 Rocket Fuel and 0.4 Liquid Oxygen).</summary>
    public required float FuelCapacity { get; init; }

    /// <summary>The hull's points when whole.</summary>
    public required float Hull { get; init; }

    /// <summary>The speed the thrusters add or brake for each Fuel burned (m/s per Fuel).</summary>
    public float SpeedPerFuel { get; init; } = 125f;

    /// <summary>Fuel the cruise drive burns each second of cruising.</summary>
    public float CruiseFuelPerSecond { get; init; } = 0.15f;

    /// <summary>With the tank empty, the part of the top speed and of every thrust that is left.</summary>
    public float EmptyThrust { get; init; } = 0.1f;

    /// <summary>Whether it carries guns. An AI ship without them flees a grudge rather than fighting it.</summary>
    public bool Armed { get; init; }

    /// <summary>
    /// This type with upgrades fitted (<see cref="ShipUpgrades"/>): Cargo Racks set the hold,
    /// Thrusters multiply the top speed (the time to reach it stays, so the acceleration rises).
    /// </summary>
    public ShipDef With(ShipUpgrades upgrades)
    {
        return this with
        {
            HoldCapacity = upgrades.HoldCapacity(HoldCapacity),
            TopSpeed = TopSpeed * upgrades.SpeedFactor
        };
    }

    /// <summary>The first ship: quick and nimble, 16 m long with a 16 m wingspan.</summary>
    public static readonly ShipDef Scout = new()
    {
        Name = "Scout",
        TopSpeed = 250f,
        TopSpeedSeconds = 25f / 3f,
        HoldCapacity = 25f,
        SideAccel = 36f,
        StrafeSpeed = 50f,
        TurnRate = 1.6f,
        RollRate = 2.4f,
        AngularAccel = 6f,
        HalfExtents = new Vector3(8f, 2.25f, 8f),
        Density = 80f,
        EyePoint = new Vector3(0f, 0.9f, -4f),
        GunPoint = new Vector3(7.4f, -0.375f, 2.7f),
        FuelCapacity = 300f,
        Hull = 100f,
        Armed = true
    };

    /// <summary>The AI's patrol ship: larger and a little slower than the Scout (23 m long, a 23 m swept wing), armed, burning no fuel.</summary>
    public static readonly ShipDef Patrol = new()
    {
        Name = "Patrol",
        TopSpeed = 200f,
        TopSpeedSeconds = 8f,
        HoldCapacity = 0f,
        SideAccel = 30f,
        StrafeSpeed = 40f,
        TurnRate = 1.4f,
        RollRate = 2f,
        AngularAccel = 5f,
        HalfExtents = new Vector3(11.5f, 3f, 11.5f),
        Density = 80f,
        EyePoint = new Vector3(0f, 1.2f, -5.75f),
        GunPoint = new Vector3(10.9f, 0f, 6.4f),
        FuelCapacity = 0f,
        Hull = 60f,
        Armed = true
    };
}

/// <summary>
/// The pilot's input for one tick, set by the presentation before each step. Axes are the ship's
/// own: x right, y up, -z forward.
/// </summary>
public struct ShipIntent
{
    /// <summary>Held throttle up (1) or down (-1).</summary>
    public float ThrottleChange;

    /// <summary>A press that sets the throttle to zero.</summary>
    public bool ThrottleZero;

    /// <summary>A speed to hold (matching another ship, F): the throttle sweeps to it while no throttle change is held; null leaves the throttle alone.</summary>
    public float? MatchSpeed;

    /// <summary>Sideways (x) and vertical (y) speed asked for, each -1 to 1.</summary>
    public Vector2 Strafe;

    /// <summary>Turn rate asked for: x pitch, y yaw, z roll, each -1 to 1.</summary>
    public Vector3 Turn;

    /// <summary>A press of the cruise control: engage, cancel the charge, or drop out.</summary>
    public bool Cruise;

    /// <summary>The trigger held: the laser fires whenever it is ready.</summary>
    public bool Fire;

    /// <summary>The AI ship (by target id) the player's guns favor as their target, the one F matches; null leaves it to <see cref="StarSystem.GunTarget"/>.</summary>
    public int? Focus;

    /// <summary>
    /// The reticle's line of sight in the ship's frame: where the player's view is (<see
    /// cref="AimFrom"/>) and which way its center looks (<see cref="AimAlong"/>, a unit vector). The
    /// guns aim down it, so what is under the reticle is what is hit; null aims them down the nose line.
    /// </summary>
    public Vector3? AimFrom;
    public Vector3? AimAlong;
}

/// <summary>
/// The player's ship while it is in space: its pose, motion, and throttle, with the pose before the
/// last step for drawing between ticks.
/// </summary>
public sealed class Ship
{
    internal int Body { get; init; }

    /// <summary>Its type's numbers with its upgrades fitted; fitting one changes them at once (<see cref="StarSystem.Refit"/>).</summary>
    public ShipDef Def { get; internal set; } = ShipDef.Scout;

    public SpacePos Position { get; internal set; }
    public Quaternion Rotation { get; internal set; } = Quaternion.Identity;
    public SpacePos PreviousPosition { get; internal set; }
    public Quaternion PreviousRotation { get; internal set; } = Quaternion.Identity;

    /// <summary>World velocity (m/s).</summary>
    public Vector3 Velocity { get; internal set; }

    /// <summary>World angular velocity (rad/s).</summary>
    public Vector3 Spin { get; internal set; }

    /// <summary>The gun that fires next: -1 the left, 1 the right; each shot passes to the other.</summary>
    public int NextGun { get; internal set; } = -1;

    /// <summary>The forward speed the ship holds, 0 up to its top speed (m/s).</summary>
    public float Throttle { get; internal set; }

    /// <summary>Speed along the nose (m/s; negative when drifting backward).</summary>
    public float ForwardSpeed => -(Rotation.Inverse() * Velocity).Z;

    /// <summary>The direction the nose points, in world axes.</summary>
    public Vector3 Forward => Rotation * Vector3.Forward;
}

/// <summary>One rock of an asteroid field. Static rocks never move; dynamic ones drift when hit.</summary>
public sealed class Rock
{
    internal int Body { get; init; }

    /// <summary>Its place in the system's rock list, stable for a seed (saves name rocks by it).</summary>
    public required int Index { get; init; }

    /// <summary>The field it belongs to (its index in the layout's fields).</summary>
    public required int Field { get; init; }

    /// <summary>The hull's points in the rock's own frame: an icosahedron's 12 vertices, stretched.</summary>
    public required Vector3[] Points { get; init; }

    public required bool Dynamic { get; init; }

    public SpacePos Position { get; internal set; }
    public Quaternion Rotation { get; internal set; } = Quaternion.Identity;
    public SpacePos PreviousPosition { get; internal set; }
    public Quaternion PreviousRotation { get; internal set; } = Quaternion.Identity;
    public Vector3 Velocity { get; internal set; }
    public Vector3 Spin { get; internal set; }
}
