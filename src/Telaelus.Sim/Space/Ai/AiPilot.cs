using System;
using Godot;

namespace Telaelus.Sim.Space.Ai;

/// <summary>
/// Turns the goal the tree set into the <see cref="ShipIntent"/> the keyboard would make, every
/// tick: each goal gives a desired velocity, the arc rule keeps a fast ship turning rather than
/// flipping, avoidance steers round rocks, and a controller points the nose and sets the throttle
/// and strafe. See "The pilot" in docs/blueprints/space.md.
/// </summary>
public static class AiPilot
{
    /// <summary>Above this speed a ship turns in arcs; in a fight it never flies slower (m/s).</summary>
    public const float CombatSpeed = 150f;

    /// <summary>Above the combat speed the desired velocity stays within this of the current one (degrees).</summary>
    public const float MaxTurnPerGoal = 60f;

    /// <summary>How far behind the target's tail an attacking ship sits (m).</summary>
    public const float PursueDistance = 400f;

    /// <summary>How wide of the target a head-on pass goes (m).</summary>
    public const float PassOffset = 300f;

    /// <summary>Avoidance looks this far ahead (s of travel).</summary>
    public const float LookAheadSeconds = 2f;

    /// <summary>A jink lasts this long (s), and asks for up to this much strafe.</summary>
    public const double JinkSeconds = 1.0;

    public const float JinkStrength = 0.6f;

    /// <summary>A threat's nose this near me (degrees) makes a fleeing ship jink.</summary>
    public const float FleeJinkNose = 30f;

    /// <summary>The share of the forward thrust a ship counts on to brake, leaving room for turning.</summary>
    private const float BrakeShare = 0.6f;

    /// <summary>How quickly station keeping closes a small gap (1/s).</summary>
    private const float StationGain = 0.8f;

    /// <summary>How quickly the nose closes a small angle (1/s).</summary>
    private const float NoseGain = 3f;

    /// <summary>The ship's distance from its place on its patrol's loop (m).</summary>
    public static float DistanceFromStation(AiShip ai)
    {
        if (ai.Ship is not Ship ship)
        {
            return 0f;
        }
        (SpacePos at, _, _) = ai.Patrol.Route.Station(ai.Slot, ai.System.Time);
        return (float)SpacePos.Distance(ship.Position, at);
    }

    /// <summary>The intent for this tick, from the goal on the blackboard.</summary>
    public static ShipIntent Fly(AiShip ai, float dt)
    {
        Ship ship = ai.Ship!;
        Blackboard board = ai.Board;
        ShipDef def = ai.Def;
        AiSettings settings = ai.Settings;
        double now = ai.System.Time;
        Ship? target = AiSenses.Target(ai);
        GoalKind goal = target is null ? GoalKind.Follow : board.Goal;
        Vector3 desired;
        Vector3? rollUp = null;
        bool combat = true;
        bool jink = false;
        switch (goal)
        {
            case GoalKind.Pursue:
                desired = Pursue(ship, target!, def, settings);
                break;
            case GoalKind.Evade:
                desired = Evade(ai, ship, target!, def);
                jink = true;
                break;
            case GoalKind.SetUp:
                desired = SetUp(ai, ship, target!, def);
                break;
            case GoalKind.Flee:
                desired = (ship.Position - target!.Position).Normalized() * def.TopSpeed;
                jink = FightGeometry.Measure(ship.Position, ship.Forward, target.Position, target.Forward).ItsNoseOnMe < FleeJinkNose;
                break;
            default:
                (SpacePos at, Vector3 velocity, _) = ai.Patrol.Route.Station(ai.Slot, now);
                desired = StationVelocity(ship, at, velocity, def);
                rollUp = ai.Patrol.Route.Up;
                combat = false;
                break;
        }
        desired = Arc(ship, desired, combat, settings);
        desired = Avoid(ai, ship, desired);
        Vector2 strafe = Vector2.Zero;
        if (jink)
        {
            if (now >= board.JinkUntil)
            {
                board.Jink = new Vector2(board.Random.NextSigned(), board.Random.NextSigned()) * settings.JinkStrength;
                board.JinkUntil = now + settings.JinkSeconds;
            }
            strafe = board.Jink;
        }
        return Control(ship, def, desired, rollUp, strafe, combat, dt, settings);
    }

    /// <summary>
    /// Keeping station on a point that moves at a velocity: that velocity, plus a closing speed
    /// toward the point that can still brake to a stop on it (and eases in near it), within the top
    /// speed. With a velocity of zero it arrives at the point and stops.
    /// </summary>
    public static Vector3 StationVelocity(Ship ship, SpacePos at, Vector3 velocity, ShipDef def)
    {
        Vector3 gap = at - ship.Position;
        float distance = gap.Length();
        Vector3 desired = velocity;
        if (distance > 1e-3f)
        {
            float closing = Mathf.Min(Mathf.Sqrt(2f * def.ForwardAccel * BrakeShare * distance), StationGain * distance);
            desired += gap / distance * closing;
        }
        return desired.LimitLength(def.TopSpeed);
    }

    /// <summary>A target within the laser's range and this near the nose (degrees) is chased by lead pursuit.</summary>
    public const float LeadPursuitNose = 60f;

    /// <summary>
    /// Attack: station on a point <see cref="PursueDistance"/> behind the target's tail, at its
    /// velocity (lag pursuit). An armed ship with the target ahead within the laser's range flies at
    /// the station's speed along the gunner's lead instead (lead pursuit), so it can shoot.
    /// </summary>
    public static Vector3 Pursue(Ship ship, Ship target, ShipDef def, AiSettings settings)
    {
        SpacePos tail = target.Position + (-target.Forward * settings.PursueDistance);
        Vector3 station = StationVelocity(ship, tail, target.Velocity, def);
        Vector3 line = target.Position - ship.Position;
        if (def.Armed && line.Length() <= Laser.Range && Mathf.RadToDeg(ship.Forward.AngleTo(line)) < settings.LeadPursuitNose)
        {
            return AiGunner.LeadDirection(ship, target) * Mathf.Max(station.Length(), settings.CombatSpeed);
        }
        return station;
    }

    /// <summary>
    /// Evade: a break turn across the threat's line of sight, the way nearest the current velocity,
    /// at the top speed. Flying along the line, it keeps a seeded direction square to it, turned away
    /// from any rock or planet within <see cref="LookAheadSeconds"/>.
    /// </summary>
    public static Vector3 Evade(AiShip ai, Ship ship, Ship threat, ShipDef def)
    {
        Vector3 line = (ship.Position - threat.Position).Normalized();
        Vector3 direction = FightGeometry.BreakDirection(line, ship.Velocity) ?? KeptBreak(ai, ship, line, def);
        return direction * def.TopSpeed;
    }

    /// <summary>
    /// Set up from neutral: while in front of the target, pass it <see cref="PassOffset"/> to the
    /// side already held (square to its path, above and below included; a seeded side when dead
    /// ahead); once past it, turn onto its tail as in pursuit.
    /// </summary>
    public static Vector3 SetUp(AiShip ai, Ship ship, Ship target, ShipDef def)
    {
        Vector3 path = target.Forward;
        Vector3 offset = ship.Position - target.Position;
        if (offset.Dot(path) <= 0f)
        {
            return Pursue(ship, target, def, ai.Settings);
        }
        Vector3 side = offset - path * offset.Dot(path);
        Vector3 sideDirection = side.Length() > 1f ? side.Normalized() : KeptBreak(ai, ship, path, def);
        SpacePos pass = target.Position + sideDirection * ai.Settings.PassOffset;
        return (pass - ship.Position).Normalized() * def.TopSpeed;
    }

    /// <summary>The blackboard's kept direction square to a line, drawn afresh (and turned from obstacles) when it no longer is.</summary>
    private static Vector3 KeptBreak(AiShip ai, Ship ship, Vector3 line, ShipDef def)
    {
        Blackboard board = ai.Board;
        if (board.BreakDirection.LengthSquared() > 0.5f && Mathf.Abs(board.BreakDirection.Dot(line)) < 0.3f)
        {
            return board.BreakDirection;
        }
        Vector3 direction = FightGeometry.Square(line, board.Random.NextDirection());
        float reach = Mathf.Max(ship.Velocity.Length(), ai.Settings.CombatSpeed) * LookAheadSeconds;
        SpacePos from = ship.Position + direction * (def.HalfExtents.Length() + 2f);
        for (int turn = 0; turn < 4 && ai.System.ObstacleAhead(from, direction * reach, out _, out _); turn++)
        {
            direction = new Quaternion(line, Mathf.Pi / 2f) * direction;
            from = ship.Position + direction * (def.HalfExtents.Length() + 2f);
        }
        board.BreakDirection = direction;
        return direction;
    }

    /// <summary>
    /// Turns are arcs, never flips: above the combat speed the desired velocity is held within
    /// <see cref="MaxTurnPerGoal"/> of the current one, so a goal behind is reached by a turning
    /// circle. In a fight the speed asked for is at least the combat speed.
    /// </summary>
    public static Vector3 Arc(Ship ship, Vector3 desired, bool combat, AiSettings settings)
    {
        float speed = desired.Length();
        Vector3 velocity = ship.Velocity;
        float current = velocity.Length();
        Vector3 direction = speed > 1e-3f ? desired / speed : current > 1e-3f ? velocity / current : ship.Forward;
        if (combat)
        {
            speed = Mathf.Max(speed, settings.CombatSpeed);
        }
        if (current > settings.CombatSpeed)
        {
            Vector3 heading = velocity / current;
            float angle = heading.AngleTo(direction);
            float limit = Mathf.DegToRad(settings.MaxTurnPerGoal);
            if (angle > limit)
            {
                Vector3 axis = heading.Cross(direction);
                if (axis.LengthSquared() < 1e-8f)
                {
                    // Dead behind: pitch up (any way would do; this one is the ship's own).
                    axis = ship.Rotation * Vector3.Right;
                }
                direction = new Quaternion(axis.Normalized(), limit) * heading;
            }
        }
        return direction * speed;
    }

    /// <summary>
    /// Under every goal: a ray cast ahead along the desired path (<see cref="LookAheadSeconds"/> of
    /// travel) that finds a rock or planet bends the path away from it, harder the nearer it is.
    /// </summary>
    public static Vector3 Avoid(AiShip ai, Ship ship, Vector3 desired)
    {
        float speed = desired.Length();
        float travel = Mathf.Max(Mathf.Max(speed, ship.Velocity.Length()), 50f);
        Vector3 direction = speed > 1e-3f ? desired / speed : ship.Forward;
        float reach = travel * LookAheadSeconds;
        float clearance = ai.Def.HalfExtents.Length() + 2f;
        SpacePos from = ship.Position + direction * clearance;
        long started = ai.System.AiStats.Start();
        bool blocked = ai.System.ObstacleAhead(from, direction * reach, out SpacePos hit, out SpacePos center);
        if (ai.System.AiStats.Timing)
        {
            long spent = System.Diagnostics.Stopwatch.GetTimestamp() - started;
            ai.System.AiStats.Move(AiLayer.Pilot, AiLayer.Rays, spent);
        }
        if (!blocked)
        {
            return desired;
        }
        Vector3 away = hit - center;
        away -= direction * away.Dot(direction);
        if (away.LengthSquared() < 1e-6f)
        {
            away = FightGeometry.Square(direction, ship.Rotation * Vector3.Up);
        }
        float near = 1f - Mathf.Clamp((float)SpacePos.Distance(from, hit) / reach, 0f, 1f);
        Vector3 bent = (direction + away.Normalized() * (0.5f + 1.5f * near)).Normalized();
        return bent * Mathf.Max(speed, 1f);
    }

    /// <summary>
    /// The controller: the nose turns toward the desired direction at the rate it can still stop
    /// from (so it settles without overshooting), pitch and yaw together; roll keeps the top toward
    /// the route's up while patrolling and holds steady in a fight; the throttle asks for the
    /// desired speed along the nose, less while the nose is far off (in a fight never below the
    /// combat speed); strafe trims the rest, plus any jink.
    /// </summary>
    public static ShipIntent Control(Ship ship, ShipDef def, Vector3 desired, Vector3? rollUp, Vector2 jink, bool combat, float dt, AiSettings settings)
    {
        Quaternion inverse = ship.Rotation.Inverse();
        float speed = desired.Length();
        Vector3 direction = speed > 0.5f ? desired / speed : ship.Forward;
        Vector3 local = inverse * direction;
        float angle = Vector3.Forward.AngleTo(local);
        Vector3 axis = Vector3.Forward.Cross(local);
        if (axis.LengthSquared() < 1e-10f)
        {
            axis = angle > 1f ? Vector3.Right : Vector3.Zero;
        }
        else
        {
            axis = axis.Normalized();
        }
        float rate = Mathf.Min(def.TurnRate, Mathf.Min(Mathf.Sqrt(def.AngularAccel * angle), NoseGain * angle));
        Vector3 spin = axis * rate;
        var turn = new Vector3(spin.X / def.TurnRate, spin.Y / def.TurnRate, 0f);
        if (rollUp is Vector3 up)
        {
            Vector3 upLocal = inverse * up;
            float roll = Mathf.Atan2(-upLocal.X, upLocal.Y);
            float rollRate = Mathf.Min(def.RollRate, Mathf.Min(Mathf.Sqrt(def.AngularAccel * Mathf.Abs(roll)), NoseGain * Mathf.Abs(roll)));
            turn.Z = Mathf.Sign(roll) * rollRate / def.RollRate;
        }

        float along = Mathf.Cos(angle);
        float wanted = speed * Mathf.Clamp((along - 0.2f) / 0.8f, 0f, 1f);
        if (combat)
        {
            wanted = Mathf.Max(wanted, settings.CombatSpeed);
        }
        wanted = Mathf.Min(wanted, def.TopSpeed);
        float sweep = def.TopSpeed / def.ThrottleSweepSeconds;
        Vector3 localDesired = inverse * desired;
        var strafe = new Vector2(localDesired.X / def.StrafeSpeed, localDesired.Y / def.StrafeSpeed) + jink;
        return new ShipIntent
        {
            ThrottleChange = Mathf.Clamp((wanted - ship.Throttle) / (sweep * dt), -1f, 1f),
            Strafe = new Vector2(Mathf.Clamp(strafe.X, -1f, 1f), Mathf.Clamp(strafe.Y, -1f, 1f)),
            Turn = turn
        };
    }
}
