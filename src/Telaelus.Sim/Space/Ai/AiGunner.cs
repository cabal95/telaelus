using Godot;

namespace Telaelus.Sim.Space.Ai;

/// <summary>
/// Beside the pilot: leads the target and fires whenever the nose is on the lead point, with a
/// seeded aim error as the difficulty dial (space.md, "The gunner").
/// </summary>
public static class AiGunner
{
    /// <summary>The most the aim point is moved off the lead, on each of two axes square to it (degrees).</summary>
    public const float AimErrorDegrees = 0.75f;

    /// <summary>The gunner fires while the nose is within this of its aim point (degrees).</summary>
    public const float FireConeDegrees = 3f;

    /// <summary>AI gunners hold fire past this (m): beyond it the aim error alone misses a hull nearly always. The laser reaches farther.</summary>
    public const float GunRange = 1_200f;

    /// <summary>The aim error is drawn again this often (s).</summary>
    public const double AimErrorSeconds = 0.5;

    /// <summary>
    /// When a bolt fired now at <paramref name="speed"/> meets a target at <paramref name="offset"/>
    /// moving at <paramref name="velocity"/> (both relative to the shooter): the smallest positive
    /// t with |offset + velocity t| = speed t. Null when the bolt can never catch it.
    /// </summary>
    public static float? Intercept(Vector3 offset, Vector3 velocity, float speed)
    {
        float a = velocity.Dot(velocity) - speed * speed;
        float b = 2f * offset.Dot(velocity);
        float c = offset.Dot(offset);
        if (Mathf.Abs(a) < 1e-6f)
        {
            if (Mathf.Abs(b) < 1e-6f)
            {
                return null;
            }
            float t = -c / b;
            return t > 0f ? t : null;
        }
        float discriminant = b * b - 4f * a * c;
        if (discriminant < 0f)
        {
            return null;
        }
        float root = Mathf.Sqrt(discriminant);
        float t1 = (-b - root) / (2f * a);
        float t2 = (-b + root) / (2f * a);
        float first = Mathf.Min(t1, t2);
        float second = Mathf.Max(t1, t2);
        if (first > 0f)
        {
            return first;
        }
        return second > 0f ? second : null;
    }

    /// <summary>
    /// The direction to fire along so a bolt meets the target if it flies on as it is (or at
    /// <paramref name="targetVelocity"/>, the velocity a late pilot sees); straight at it when no
    /// lead exists.
    /// </summary>
    public static Vector3 LeadDirection(Ship shooter, Ship target, Vector3 targetAccel = default, Vector3? targetVelocity = null)
    {
        Vector3 offset = target.Position - shooter.Position;
        Vector3 velocity = (targetVelocity ?? target.Velocity) - shooter.Velocity;
        float t = Intercept(offset, velocity, Laser.BoltSpeed) ?? offset.Length() / Laser.BoltSpeed;
        Vector3 lead = offset + velocity * t;
        if (targetAccel != Vector3.Zero)
        {
            // A target that is turning or speeding up: its path bends by half its acceleration times
            // the flight time squared.
            Vector3 bend = targetAccel * 0.5f;
            lead += bend * t * t;
            t = lead.Length() / Laser.BoltSpeed;
            lead = offset + velocity * t + bend * t * t;
        }
        return lead.LengthSquared() > 1e-6f ? lead.Normalized() : offset.Normalized();
    }

    /// <summary>How much of a new acceleration reading the smoothed one takes each tick.</summary>
    private const float AccelSmoothing = 0.3f;

    /// <summary>
    /// Watches the target each tick: its acceleration, from the change in its velocity since the last
    /// tick, smoothed (a new target starts from none). The lead bends with it.
    /// </summary>
    public static void Track(AiShip ai, float dt)
    {
        Blackboard board = ai.Board;
        if (AiSenses.Target(ai) is not Ship target || dt <= 0f)
        {
            board.TrackedTarget = Blackboard.NoTarget;
            board.TargetAccel = Vector3.Zero;
            return;
        }
        float reaction = ai.Settings.ReactionSeconds;
        if (board.TrackedTarget == board.Target)
        {
            Vector3 seen = (target.Velocity - board.TargetVelocity) / dt;
            board.TargetAccel = board.TargetAccel.Lerp(seen, AccelSmoothing);
            board.LaggedVelocity = reaction > 0f
                ? board.LaggedVelocity.Lerp(target.Velocity, Mathf.Min(1f, dt / reaction))
                : target.Velocity;
        }
        else
        {
            board.TargetAccel = Vector3.Zero;
            board.TrackedTarget = board.Target;
            board.LaggedVelocity = target.Velocity;
        }
        board.TargetVelocity = target.Velocity;
    }

    /// <summary>
    /// How an AI ship sees its target's motion for the lead: its tracked acceleration and its own
    /// velocity; or, for a late pilot (<see cref="AiSettings.ReactionSeconds"/>), no acceleration
    /// and the velocity as it was about that long ago (smoothed).
    /// </summary>
    public static (Vector3 Accel, Vector3? Velocity) Seen(AiShip ai) =>
        ai.Settings.ReactionSeconds > 0f && ai.Board.TrackedTarget == ai.Board.Target
            ? (Vector3.Zero, ai.Board.LaggedVelocity)
            : (ai.Board.TargetAccel, null);

    /// <summary>The lead for an AI ship's target, as it sees the target (<see cref="Seen"/>).</summary>
    public static Vector3 LeadDirection(AiShip ai, Ship ship, Ship target)
    {
        (Vector3 accel, Vector3? velocity) = Seen(ai);
        return LeadDirection(ship, target, accel, velocity);
    }

    /// <summary>
    /// Whether to fire this tick: the ship is armed, its goal is one of the fight's (weapons free),
    /// the target is within the laser's range, and the nose is within <see cref="FireConeDegrees"/>
    /// of the lead moved by the aim error (drawn again each <see cref="AimErrorSeconds"/>).
    /// </summary>
    public static bool Trigger(AiShip ai, Ship ship, Ship target, double now)
    {
        GoalKind goal = ai.Board.Goal;
        bool weaponsFree = goal is GoalKind.Pursue or GoalKind.Evade or GoalKind.SetUp or GoalKind.BreakCircle;
        Blackboard board = ai.Board;
        Vector3 last = board.LastForward;
        board.LastForward = ship.Forward;
        if (!ai.Def.Armed || !weaponsFree)
        {
            return false;
        }
        Vector3 offset = target.Position - ship.Position;
        if (offset.Length() > Mathf.Min(ai.Settings.GunRange, Laser.Range))
        {
            return false;
        }
        if (now >= board.AimUntil)
        {
            float most = Mathf.DegToRad(ai.Settings.AimErrorDegrees);
            board.AimError = new Vector2(board.Random.NextSigned(), board.Random.NextSigned()) * most;
            board.AimUntil = now + ai.Settings.AimErrorSeconds;
        }
        Vector3 aim = Aimed(LeadDirection(ai, ship, target), board.AimError);
        return Mathf.RadToDeg(SweepAngle(last, ship.Forward, aim)) <= ai.Settings.FireConeDegrees;
    }

    /// <summary>
    /// The nearest a nose sweeping from one direction to another (along the shorter arc) came to an
    /// aim (radians): a snap shot fires when the nose swept through the aim between two ticks. With
    /// no earlier nose it is the angle from the current one.
    /// </summary>
    public static float SweepAngle(Vector3 from, Vector3 to, Vector3 aim)
    {
        float atEnd = to.AngleTo(aim);
        if (from.LengthSquared() < 0.5f)
        {
            return atEnd;
        }
        float nearest = Mathf.Min(atEnd, from.AngleTo(aim));
        Vector3 normal = from.Cross(to);
        if (normal.LengthSquared() < 1e-10f)
        {
            return nearest;
        }
        normal = normal.Normalized();
        Vector3 inPlane = aim - normal * aim.Dot(normal);
        if (inPlane.LengthSquared() < 1e-10f)
        {
            return nearest;
        }
        inPlane = inPlane.Normalized();
        float sweep = from.AngleTo(to);
        if (from.AngleTo(inPlane) <= sweep && to.AngleTo(inPlane) <= sweep)
        {
            nearest = Mathf.Min(nearest, aim.AngleTo(inPlane));
        }
        return nearest;
    }

    /// <summary>A direction turned by an error (radians) on two axes square to it.</summary>
    public static Vector3 Aimed(Vector3 direction, Vector2 error)
    {
        Vector3 across = direction.Cross(Mathf.Abs(direction.Dot(Vector3.Up)) > 0.99f ? Vector3.Right : Vector3.Up).Normalized();
        Vector3 up = across.Cross(direction).Normalized();
        return (direction + across * Mathf.Tan(error.X) + up * Mathf.Tan(error.Y)).Normalized();
    }
}
