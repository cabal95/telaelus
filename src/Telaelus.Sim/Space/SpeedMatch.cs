using Godot;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Space;

/// <summary>
/// Matching speed (F in flight): which AI ship the player would match, and the speed to hold. The
/// ship is the awake one nearest the reticle (the smallest angle off the nose, within
/// <see cref="MatchCone"/>) within <see cref="MatchRange"/>; the match lets go once that ship is gone
/// or farther than <see cref="ReleaseRange"/>.
/// </summary>
public static class SpeedMatch
{
    /// <summary>A ship farther than this (m) is not offered for a match.</summary>
    public const float MatchRange = 2_000f;

    /// <summary>A ship more than this off the nose (degrees) is not offered.</summary>
    public const float MatchCone = 30f;

    /// <summary>A held match lets go when its ship is farther than this (m).</summary>
    public const float ReleaseRange = 4_000f;

    /// <summary>The AI ship F would match now, or null when none is ahead within range.</summary>
    public static AiShip? Candidate(StarSystem system)
    {
        if (system.Ship is not Ship own)
        {
            return null;
        }
        AiShip? best = null;
        float bestAngle = MatchCone;
        foreach (AiShip ai in system.AiShips)
        {
            if (ai.Ship is not Ship other)
            {
                continue;
            }
            Vector3 offset = other.Position - own.Position;
            float distance = offset.Length();
            if (distance > MatchRange || distance < 1f)
            {
                continue;
            }
            float angle = Mathf.RadToDeg(own.Forward.AngleTo(offset));
            if (angle < bestAngle)
            {
                bestAngle = angle;
                best = ai;
            }
        }
        return best;
    }

    /// <summary>The speed a match on <paramref name="ai"/> holds, or null when the match has let go (the ship is gone or out of reach).</summary>
    public static float? Speed(StarSystem system, AiShip ai)
    {
        if (system.Ship is not Ship own || ai.Ship is not Ship other || SpacePos.Distance(own.Position, other.Position) > ReleaseRange)
        {
            return null;
        }
        return other.Velocity.Length();
    }
}
