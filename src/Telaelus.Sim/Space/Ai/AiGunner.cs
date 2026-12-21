using Godot;

namespace Telaelus.Sim.Space.Ai;

/// <summary>
/// Beside the pilot: leads the target and fires whenever the nose is on the lead point, with a
/// seeded aim error as the difficulty dial (space.md, "The gunner").
/// </summary>
public static class AiGunner
{
    /// <summary>The most the aim point is moved off the lead, on each of two axes square to it (degrees).</summary>
    public const float AimErrorDegrees = 1.5f;

    /// <summary>The gunner fires while the nose is within this of its aim point (degrees).</summary>
    public const float FireConeDegrees = 3f;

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

    /// <summary>The direction to fire along so a bolt meets the target if it flies on as it is; straight at it when no lead exists.</summary>
    public static Vector3 LeadDirection(Ship shooter, Ship target)
    {
        Vector3 offset = target.Position - shooter.Position;
        Vector3 velocity = target.Velocity - shooter.Velocity;
        float t = Intercept(offset, velocity, Laser.BoltSpeed) ?? offset.Length() / Laser.BoltSpeed;
        Vector3 lead = offset + velocity * t;
        return lead.LengthSquared() > 1e-6f ? lead.Normalized() : offset.Normalized();
    }

    /// <summary>
    /// Whether to fire this tick: the ship is armed, its goal is one of the fight's (weapons free),
    /// the target is within the laser's range, and the nose is within <see cref="FireConeDegrees"/>
    /// of the lead moved by the aim error (drawn again each <see cref="AimErrorSeconds"/>).
    /// </summary>
    public static bool Trigger(AiShip ai, Ship ship, Ship target, double now)
    {
        GoalKind goal = ai.Board.Goal;
        bool weaponsFree = goal is GoalKind.Pursue or GoalKind.Evade or GoalKind.SetUp;
        if (!ai.Def.Armed || !weaponsFree)
        {
            return false;
        }
        Vector3 offset = target.Position - ship.Position;
        if (offset.Length() > Laser.Range)
        {
            return false;
        }
        Blackboard board = ai.Board;
        if (now >= board.AimUntil)
        {
            float most = Mathf.DegToRad(ai.Settings.AimErrorDegrees);
            board.AimError = new Vector2(board.Random.NextSigned(), board.Random.NextSigned()) * most;
            board.AimUntil = now + ai.Settings.AimErrorSeconds;
        }
        Vector3 aim = Aimed(LeadDirection(ship, target), board.AimError);
        return Mathf.RadToDeg(ship.Forward.AngleTo(aim)) <= ai.Settings.FireConeDegrees;
    }

    /// <summary>A direction turned by an error (radians) on two axes square to it.</summary>
    public static Vector3 Aimed(Vector3 direction, Vector2 error)
    {
        Vector3 across = direction.Cross(Mathf.Abs(direction.Dot(Vector3.Up)) > 0.99f ? Vector3.Right : Vector3.Up).Normalized();
        Vector3 up = across.Cross(direction).Normalized();
        return (direction + across * Mathf.Tan(error.X) + up * Mathf.Tan(error.Y)).Normalized();
    }
}
