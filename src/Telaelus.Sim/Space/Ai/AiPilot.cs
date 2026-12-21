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

    /// <summary>Breaking a turning fight, the ship slows to this to tighten its circle (m/s); the radius is speed over turn rate.</summary>
    public const float TurnSpeed = 90f;

    /// <summary>Breaking a turning fight, a target whose nose is this near me (degrees) is passed as head on, not tightened onto.</summary>
    public const float HeadOnNose = 60f;

    /// <summary>Head on, a ship breaks off its shot to pass to the side this far from the target (m).</summary>
    public const float MergeDistance = 500f;

    /// <summary>Tightening, the nose within this of the lead (degrees) chases at the pursuit's speed; past twice it flies at the turn speed.</summary>
    public const float TightenNoseOn = 6f;

    /// <summary>Breaking a turning fight, a pull out of the circle's plane lasts this long (s).</summary>
    public const double PullSeconds = 3.0;

    /// <summary>Nearer the target than this (m) a pursuer asks for no more speed than the target's, so it drifts back.</summary>
    public const float MinRange = 250f;

    /// <summary>A break turn lasts this long (s), then the ship extends.</summary>
    public const double BreakSeconds = 2.0;

    /// <summary>Between breaks an evading ship flies near straight this long (s).</summary>
    public const double ExtendSeconds = 2.0;

    /// <summary>In a fight the pilot asks for at most this share of the turn rate, outside a hard break or a tightening turn.</summary>
    public const float TurnEffort = 0.4f;

    /// <summary>A hard break, at the full turn rate, lasts at most this long (s), then cannot start again for <see cref="HardBreakCooldown"/>.</summary>
    public const double HardBreakSeconds = 1.5;

    public const double HardBreakCooldown = 4.0;

    /// <summary>A threat's nose this near me (degrees), within its gun range, makes an evading ship break hard.</summary>
    public const float HardBreakNose = 10f;

    /// <summary>Extending, the jink's weave turns the held heading by at most this (radians, about 8°), so the path stays within 10° of it.</summary>
    private const float ExtendWeave = 0.14f;

    /// <summary>In a fight, wingmates of one patrol keep this far apart (m).</summary>
    public const float Separation = 150f;

    /// <summary>How far behind the target's tail an attacking ship sits (m).</summary>
    public const float PursueDistance = 400f;

    /// <summary>How wide of the target a head-on pass goes (m).</summary>
    public const float PassOffset = 300f;

    /// <summary>Avoidance looks this far ahead (s of travel).</summary>
    public const float LookAheadSeconds = 2f;

    /// <summary>A jink lasts this long (s), and asks for up to this much strafe.</summary>
    public const double JinkSeconds = 1.0;

    public const float JinkStrength = 0.3f;

    /// <summary>A threat's nose this near me (degrees) makes a fleeing ship jink.</summary>
    public const float FleeJinkNose = 30f;

    /// <summary>The share of the forward thrust a ship counts on to brake, leaving room for turning.</summary>
    private const float BrakeShare = 0.6f;

    /// <summary>How quickly station keeping closes a small gap (1/s).</summary>
    private const float StationGain = 0.8f;

    /// <summary>How quickly the nose closes a small angle (1/s).</summary>
    private const float NoseGain = 3f;

    /// <summary>Aiming (with the aim's turn fed forward), the nose closes a small angle this much quicker (1/s), so it holds a lead within a hull's width.</summary>
    private const float AimGain = 6f;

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
        float floor = settings.CombatSpeed;
        Vector3 follow = Vector3.Zero;
        if (goal != board.LastGoal && goal == GoalKind.Evade)
        {
            board.BreakStarted = now;
            board.BreakTurn = -1;
        }
        board.LastGoal = goal;
        Vector3 lastAim = board.LastAim;
        board.LastAim = Vector3.Zero;
        // In a fight the pilot turns at a share of the ship's rate; a hard break or tightening a
        // turning fight asks for all of it.
        bool fullRate = false;
        bool feedForward = settings.AimFeedForward > 0.5f;
        (Vector3 accel, Vector3? seen) = AiGunner.Seen(ai);
        switch (goal)
        {
            case GoalKind.Pursue:
                desired = Pursue(ship, target!, def, settings, accel, board.AimError, seen);
                follow = AimRate(board, lastAim, desired, dt);
                break;
            case GoalKind.BreakCircle:
                (desired, bool tightening) = BreakCircle(ai, ship, target!, def, now);
                if (tightening)
                {
                    floor = settings.TurnSpeed;
                    follow = AimRate(board, lastAim, desired, dt);
                    fullRate = true;
                }
                break;
            case GoalKind.Evade:
                fullRate = HardBreak(ai, ship, target!, now);
                desired = Evade(ai, ship, target!, def, now);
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
        if (combat)
        {
            desired += KeepApart(ai, ship, settings);
        }
        desired = Arc(ship, desired, combat, settings, floor);
        Vector3 unavoided = desired;
        desired = Avoid(ai, ship, desired);
        if (desired != unavoided || combat && !fullRate && PathBlocked(ai, ship, desired))
        {
            // Turning away from a rock, a planet, or a ship ahead takes the full rate, and so does
            // turning off a path still headed for one.
            fullRate = true;
        }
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
        if (!feedForward)
        {
            follow = Vector3.Zero;
        }
        float maxRate = combat && !fullRate ? def.TurnRate * Mathf.Clamp(settings.TurnEffort, 0.05f, 1f) : def.TurnRate;
        return Control(ship, def, desired, rollUp, strafe, combat, dt, settings, floor, follow, maxRate);
    }

    /// <summary>
    /// Whether an evading ship breaks hard (at the full turn rate) this tick: one already on runs
    /// out after <see cref="AiSettings.HardBreakSeconds"/>; a new one starts when the threat's nose
    /// is within <see cref="HardBreakNose"/> of the ship inside its gun range and the last has
    /// cooled down (<see cref="AiSettings.HardBreakCooldown"/>). A hard break cuts an extension
    /// short: the ship breaks at once, the way nearest its velocity.
    /// </summary>
    public static bool HardBreak(AiShip ai, Ship ship, Ship threat, double now)
    {
        Blackboard board = ai.Board;
        AiSettings settings = ai.Settings;
        if (now < board.HardBreakUntil)
        {
            return true;
        }
        if (settings.HardBreakSeconds <= 0 || now < board.HardBreakReady)
        {
            return false;
        }
        FightGeometry.Angles angles = FightGeometry.Measure(ship.Position, ship.Forward, threat.Position, threat.Forward);
        if (angles.ItsNoseOnMe >= HardBreakNose || angles.Distance >= settings.GunRange)
        {
            return false;
        }
        board.HardBreakUntil = now + settings.HardBreakSeconds;
        board.HardBreakReady = board.HardBreakUntil + settings.HardBreakCooldown;
        if (Extending(ai, now))
        {
            board.BreakStarted = now;
            board.BreakTurn = -1;
        }
        return true;
    }

    /// <summary>Whether an evading ship is in an extension (the near-straight stretch after each break) now.</summary>
    public static bool Extending(AiShip ai, double now)
    {
        double cycle = ai.Settings.BreakSeconds + ai.Settings.ExtendSeconds;
        if (cycle <= 0)
        {
            return false;
        }
        double into = (now - ai.Board.BreakStarted) % cycle;
        return into >= ai.Settings.BreakSeconds;
    }

    /// <summary>
    /// How fast the aim turns (a world angular velocity, rad/s), from last tick's aim to this one's:
    /// the nose turns at this as well as closing its angle, so it keeps up with a crossing target
    /// instead of trailing it by the rate over <see cref="NoseGain"/>. Remembers this tick's aim.
    /// </summary>
    public static Vector3 AimRate(Blackboard board, Vector3 last, Vector3 desired, float dt)
    {
        Vector3 aim = desired.LengthSquared() > 1e-6f ? desired.Normalized() : Vector3.Zero;
        board.LastAim = aim;
        if (aim == Vector3.Zero || last == Vector3.Zero || dt <= 0f)
        {
            return Vector3.Zero;
        }
        return last.Cross(aim) / dt;
    }

    /// <summary>
    /// Breaking a turning fight: tighten (slow to the turn speed and hold the nose on the lead: a
    /// turning circle's radius is speed over turn rate, so the slower ship's is smaller and its nose
    /// comes round); while a pull is on (a tightening window that made no progress), pull out of the
    /// circle's plane at the top speed, to the side drawn as Turning began. Returns the desired
    /// velocity and whether it is tightening.
    /// </summary>
    public static (Vector3 Desired, bool Tightening) BreakCircle(AiShip ai, Ship ship, Ship target, ShipDef def, double now)
    {
        AiSettings settings = ai.Settings;
        FightGeometry.Angles angles = FightGeometry.Measure(ship.Position, ship.Forward, target.Position, target.Forward);
        // The nose goes where the gunner aims: the lead moved by its aim error, so the error is in
        // the bolts.
        Vector3 lead = def.Armed
            ? AiGunner.Aimed(AiGunner.LeadDirection(ai, ship, target), ai.Board.AimError)
            : (target.Position - ship.Position).Normalized();
        if (angles.ItsNoseOnMe < HeadOnNose)
        {
            // Head on: take the shot down the line, then break off to pass to the side well before
            // the two would meet.
            if (angles.Distance > MergeDistance)
            {
                return (lead * Mathf.Max(ship.Velocity.Length(), settings.CombatSpeed), false);
            }
            return (SetUp(ai, ship, target, def), false);
        }
        if (now >= ai.Board.PullUntil)
        {
            // Slow while the nose is off the lead; with it on, close at the pursuit's speed, so a
            // target running away is not let go.
            float off = Mathf.RadToDeg(ship.Forward.AngleTo(lead));
            (Vector3 accel, Vector3? seen) = AiGunner.Seen(ai);
            float chase = Pursue(ship, target, def, settings, accel, ai.Board.AimError, seen).Length();
            float on = Mathf.Clamp((off - TightenNoseOn) / TightenNoseOn, 0f, 1f);
            return (lead * Mathf.Lerp(chase, settings.TurnSpeed, on), true);
        }
        Vector3 heading = ship.Velocity.LengthSquared() > 1f ? ship.Velocity.Normalized() : ship.Forward;
        Vector3 normal = heading.Cross(target.Position - ship.Position);
        normal = normal.LengthSquared() > 1e-6f ? normal.Normalized() : ship.Rotation * Vector3.Up;
        return ((heading + normal * ai.Board.PullSign * 1.5f).Normalized() * def.TopSpeed, false);
    }

    /// <summary>In a fight, a push away from any wingmate (a ship of its own patrol) nearer than <see cref="Separation"/>, stronger the nearer.</summary>
    public static Vector3 KeepApart(AiShip ai, Ship ship, AiSettings settings)
    {
        Vector3 push = Vector3.Zero;
        foreach (AiShip mate in ai.Patrol.Ships)
        {
            if (mate == ai || mate.Ship is not Ship other)
            {
                continue;
            }
            Vector3 away = ship.Position - other.Position;
            float distance = away.Length();
            if (distance < settings.Separation && distance > 1e-3f)
            {
                push += away / distance * (settings.Separation - distance) / settings.Separation * settings.CombatSpeed;
            }
        }
        return push;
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
    public static Vector3 Pursue(Ship ship, Ship target, ShipDef def, AiSettings settings, Vector3 targetAccel = default, Vector2 aimError = default, Vector3? targetVelocity = null)
    {
        SpacePos tail = target.Position + (-target.Forward * settings.PursueDistance);
        Vector3 station = StationVelocity(ship, tail, target.Velocity, def);
        Vector3 line = target.Position - ship.Position;
        float distance = line.Length();
        float speed = station.Length();
        if (distance < settings.MinRange)
        {
            speed = Mathf.Min(speed, target.Velocity.Length());
        }
        if (def.Armed && distance <= Laser.Range && Mathf.RadToDeg(ship.Forward.AngleTo(line)) < settings.LeadPursuitNose)
        {
            return AiGunner.Aimed(AiGunner.LeadDirection(ship, target, targetAccel, targetVelocity), aimError) * Mathf.Max(speed, settings.CombatSpeed);
        }
        return speed > 1e-3f ? station.Normalized() * speed : station;
    }

    /// <summary>
    /// Evade: break turns across the threat's line of sight at the top speed, each lasting
    /// <see cref="BreakSeconds"/> and followed by an extension (<see cref="ExtendSeconds"/>) that
    /// holds the heading the break ended on, weaving only a little: the window a pursuer gets. The
    /// first break goes the way nearest the current velocity (flying along the line, a seeded
    /// direction square to it, turned away from any rock or planet within
    /// <see cref="LookAheadSeconds"/>); each next one reverses the last if the threat's nose has
    /// followed it (one that has not, it holds, so it does not cross back over a nose that stayed
    /// put), so a defender jinks between breaks instead of holding one circle.
    /// </summary>
    public static Vector3 Evade(AiShip ai, Ship ship, Ship threat, ShipDef def, double now)
    {
        Blackboard board = ai.Board;
        Vector3 line = (ship.Position - threat.Position).Normalized();
        double cycle = Math.Max(ai.Settings.BreakSeconds + ai.Settings.ExtendSeconds, 1e-3);
        int turn = (int)((now - board.BreakStarted) / cycle);
        if (Extending(ai, now))
        {
            if (board.ExtendHeading.LengthSquared() < 0.5f)
            {
                // The path as the break ends; the break's swing carries it a few degrees on in the
                // first half second.
                board.ExtendHeading = ship.Velocity.LengthSquared() > 1f ? ship.Velocity.Normalized() : ship.Forward;
            }
            Vector3 right = FightGeometry.Square(board.ExtendHeading, ship.Rotation * Vector3.Right);
            Vector3 upward = board.ExtendHeading.Cross(right).Normalized();
            Vector3 weave = (right * board.Jink.X + upward * board.Jink.Y).LimitLength(1f) * ExtendWeave;
            Vector3 held = (board.ExtendHeading + weave).Normalized();
            return held * def.TopSpeed;
        }
        board.ExtendHeading = Vector3.Zero;
        if (turn != board.BreakTurn)
        {
            float nose = FightGeometry.Measure(ship.Position, ship.Forward, threat.Position, threat.Forward).ItsNoseOnMe;
            if (board.BreakTurn < 0 || board.EvadeDirection.LengthSquared() < 0.5f)
            {
                board.EvadeDirection = FightGeometry.BreakDirection(line, ship.Velocity) ?? KeptBreak(ai, ship, line, def);
            }
            else if (nose <= board.BreakNose)
            {
                // Its nose has followed: reverse, so it overshoots.
                board.EvadeDirection = -board.EvadeDirection;
            }
            board.BreakNose = nose;
            board.BreakTurn = turn;
        }
        Vector3 square = board.EvadeDirection - line * board.EvadeDirection.Dot(line);
        if (square.LengthSquared() < 0.04f)
        {
            square = KeptBreak(ai, ship, line, def);
        }
        board.EvadeDirection = square.Normalized();
        // Weave: each jink tilts the break's plane about the line of sight and tightens or loosens
        // it, so its path cannot be led from its turn a moment ago.
        Vector3 weaved = new Quaternion(line, board.Jink.X * EvadeWeave) * board.EvadeDirection;
        weaved = (weaved + line * (board.Jink.Y * 0.5f)).Normalized();
        return weaved * def.TopSpeed;
    }

    /// <summary>How far a full jink tilts a break turn's plane about the line of sight (radians).</summary>
    public const float EvadeWeave = 1.2f;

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
    public static Vector3 Arc(Ship ship, Vector3 desired, bool combat, AiSettings settings, float? floor = null)
    {
        float least = floor ?? settings.CombatSpeed;
        float speed = desired.Length();
        Vector3 velocity = ship.Velocity;
        float current = velocity.Length();
        Vector3 direction = speed > 1e-3f ? desired / speed : current > 1e-3f ? velocity / current : ship.Forward;
        if (combat)
        {
            speed = Mathf.Max(speed, least);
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
        if (!blocked && !ShipAhead(ai, ship, direction, reach, out hit, out center))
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
    /// Whether the ship's current path (its velocity, <see cref="BlockedPathSeconds"/> of travel)
    /// meets a rock or planet while the path it asks for turns more than
    /// <see cref="BlockedPathDegrees"/> off it: a ship turning at part of its rate would fly into
    /// what the asked-for path misses.
    /// </summary>
    public static bool PathBlocked(AiShip ai, Ship ship, Vector3 desired)
    {
        float speed = ship.Velocity.Length();
        if (speed < 50f || desired.LengthSquared() < 1e-6f)
        {
            return false;
        }
        Vector3 direction = ship.Velocity / speed;
        if (Mathf.RadToDeg(direction.AngleTo(desired)) < BlockedPathDegrees)
        {
            return false;
        }
        float clearance = ai.Def.HalfExtents.Length() + 2f;
        long started = ai.System.AiStats.Start();
        bool blocked = ai.System.ObstacleAhead(ship.Position + direction * clearance, direction * (speed * BlockedPathSeconds), out _, out _);
        if (ai.System.AiStats.Timing)
        {
            long spent = System.Diagnostics.Stopwatch.GetTimestamp() - started;
            ai.System.AiStats.Move(AiLayer.Pilot, AiLayer.Rays, spent);
        }
        return blocked;
    }

    /// <summary>The asked-for path must turn at least this far off the velocity (degrees) for <see cref="PathBlocked"/> to look.</summary>
    public const float BlockedPathDegrees = 15f;

    /// <summary>How far <see cref="PathBlocked"/> looks along the current path (s of travel): farther than avoidance, since a ship turning at part of its rate needs longer to come off it.</summary>
    public const float BlockedPathSeconds = 3f;

    /// <summary>How near the path another ship must pass (m) for avoidance to bend round it.</summary>
    public const float ShipClearance = 40f;

    /// <summary>The ship's own target is on its aim, so avoidance looks only this far ahead for it (s of travel) and this near the path (m).</summary>
    public const float TargetLookAheadSeconds = 0.5f;

    public const float TargetClearance = 15f;

    /// <summary>
    /// Whether another AI ship lies on the path ahead (within <see cref="ShipClearance"/> of it and
    /// <paramref name="reach"/> along it; its target, nearer: it is aimed at); the nearest one's
    /// nearest point on the path, and the ship.
    /// </summary>
    private static bool ShipAhead(AiShip ai, Ship ship, Vector3 direction, float reach, out SpacePos hit, out SpacePos center)
    {
        hit = ship.Position;
        center = ship.Position;
        float best = float.MaxValue;
        int target = ai.Board.Target;
        float targetReach = reach / LookAheadSeconds * TargetLookAheadSeconds;
        foreach (AiShip other in ai.System.AiShips)
        {
            if (other == ai || other.Ship is not Ship them)
            {
                continue;
            }
            bool aimed = other.Id + 1 == target;
            Vector3 offset = them.Position - ship.Position;
            float along = offset.Dot(direction);
            if (along <= 0f || along > (aimed ? targetReach : reach) || along >= best)
            {
                continue;
            }
            if ((offset - direction * along).Length() < (aimed ? TargetClearance : ShipClearance))
            {
                best = along;
                hit = ship.Position + direction * along;
                center = them.Position;
            }
        }
        return best < float.MaxValue;
    }

    /// <summary>
    /// The controller: the nose turns toward the desired direction at the rate it can still stop
    /// from (so it settles without overshooting), pitch and yaw together; roll keeps the top toward
    /// the route's up while patrolling and holds steady in a fight; the throttle asks for the
    /// desired speed along the nose, less while the nose is far off (in a fight never below the
    /// combat speed); strafe trims the rest, plus any jink.
    /// </summary>
    public static ShipIntent Control(Ship ship, ShipDef def, Vector3 desired, Vector3? rollUp, Vector2 jink, bool combat, float dt, AiSettings settings, float? floor = null, Vector3 follow = default, float? maxRate = null)
    {
        float least = floor ?? settings.CombatSpeed;
        float most = Mathf.Min(maxRate ?? def.TurnRate, def.TurnRate);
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
        float gain = follow != Vector3.Zero ? AimGain : NoseGain;
        float rate = Mathf.Min(most, Mathf.Min(Mathf.Sqrt(def.AngularAccel * angle), gain * angle));
        Vector3 spin = axis * rate;
        if (follow != Vector3.Zero)
        {
            Vector3 extra = inverse * follow;
            spin = (spin + new Vector3(extra.X, extra.Y, 0f)).LimitLength(most);
        }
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
            wanted = Mathf.Max(wanted, least);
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
