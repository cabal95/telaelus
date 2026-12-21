namespace Telaelus.Sim.Space.Ai;

/// <summary>What an AI ship knows: its target if it is in range, and how the fight with it stands.</summary>
public static class AiSenses
{
    /// <summary>A ship only knows of ships this near (m).</summary>
    public const float SensorRange = 4_000f;

    /// <summary>A grudge lasts this long after the last attack (s).</summary>
    public const double GrudgeSeconds = 60.0;

    /// <summary>The ship its grudge names, if that ship is in space and flying free (not cruising or docking).</summary>
    public static Ship? Target(AiShip ai) => ai.System.TargetShip(ai.Board.Target);

    /// <summary>Whether the target is within <see cref="SensorRange"/>.</summary>
    public static bool TargetInSensorRange(AiShip ai)
    {
        return ai.Ship is Ship self && Target(ai) is Ship target
            && SpacePos.Distance(self.Position, target.Position) < SensorRange;
    }

    /// <summary>
    /// Looks at the fight: with a grudge and the target in range, the situation follows the fight's
    /// geometry (<see cref="FightGeometry.Next"/>); otherwise it is Neutral.
    /// </summary>
    public static void Look(AiShip ai, double now)
    {
        Blackboard board = ai.Board;
        Situation next = Situation.Neutral;
        if (board.HasGrudge(now) && ai.Ship is Ship self && Target(ai) is Ship target
            && SpacePos.Distance(self.Position, target.Position) < SensorRange)
        {
            FightGeometry.Angles angles = FightGeometry.Measure(self.Position, self.Forward, target.Position, target.Forward);
            next = FightGeometry.Next(board.Situation, board.SituationSince, now, angles, ai.Settings.CommitSeconds);
        }
        if (next != board.Situation)
        {
            board.Situation = next;
            board.SituationSince = now;
        }
    }
}
