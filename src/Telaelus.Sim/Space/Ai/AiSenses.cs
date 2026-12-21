namespace Telaelus.Sim.Space.Ai;

/// <summary>What an AI ship knows: its target if it is in range, and how the fight with it stands.</summary>
public static class AiSenses
{
    /// <summary>A ship only knows of ships this near (m).</summary>
    public const float SensorRange = 4_000f;

    /// <summary>A grudge lasts this long after the last attack (s).</summary>
    public const double GrudgeSeconds = 60.0;

    /// <summary>
    /// An attacking ship judges its progress over windows of this long (s): one whose nose was within
    /// <see cref="StuckNose"/> of the target for less than <see cref="StuckShare"/> of a window is
    /// in a turning fight (Turning), and a Turning ship that again makes none pulls out of the plane.
    /// </summary>
    public const double StuckSeconds = 4.0;

    public const float StuckNose = 10f;

    public const float StuckShare = 0.25f;

    /// <summary>A turning fight is one within this (m); farther apart the ships close before they turn.</summary>
    public const float TurningRange = 1_500f;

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
    /// geometry (<see cref="FightGeometry.Next"/>); otherwise it is Neutral. An Offensive ship that
    /// makes no progress over a window (<see cref="StuckSeconds"/>) is Turning, and stays Turning
    /// while the geometry stays Offensive; a Turning window without progress starts a pull out of
    /// the plane (<see cref="AiSettings.PullSeconds"/>).
    /// </summary>
    public static void Look(AiShip ai, double now)
    {
        Blackboard board = ai.Board;
        AiSettings settings = ai.Settings;
        Situation next = Situation.Neutral;
        bool judging = false;
        if (board.HasGrudge(now) && ai.Ship is Ship self && Target(ai) is Ship target
            && SpacePos.Distance(self.Position, target.Position) < SensorRange)
        {
            FightGeometry.Angles angles = FightGeometry.Measure(self.Position, self.Forward, target.Position, target.Forward);
            Situation held = board.Situation == Situation.Turning ? Situation.Offensive : board.Situation;
            next = FightGeometry.Next(held, board.SituationSince, now, angles, settings.CommitSeconds);
            judging = next is Situation.Offensive or Situation.Neutral && angles.Distance < TurningRange;
            if (judging)
            {
                if (board.NoseWindowStart <= 0)
                {
                    board.NoseWindowStart = now;
                }
                if (now >= board.NoseWindowStart)
                {
                    board.NoseLooks++;
                    if (angles.MyNoseOnIt < settings.StuckNose)
                    {
                        board.NoseOn++;
                    }
                }
                if (now - board.NoseWindowStart >= settings.StuckSeconds)
                {
                    bool progress = board.NoseOn >= StuckShare * board.NoseLooks;
                    board.NoseWindowStart = now;
                    if (!progress && board.Stuck)
                    {
                        // A pull, then a whole window of tightening before the next is judged.
                        board.PullUntil = now + settings.PullSeconds;
                        board.NoseWindowStart = board.PullUntil;
                    }
                    board.Stuck |= !progress;
                    board.NoseLooks = 0;
                    board.NoseOn = 0;
                }
                if (board.Stuck)
                {
                    next = Situation.Turning;
                }
            }
        }
        if (!judging)
        {
            // Out of a turning fight (defending, out of range, or no fight): judge afresh next time.
            board.Stuck = false;
            board.PullUntil = 0;
            board.NoseWindowStart = 0;
            board.NoseLooks = 0;
            board.NoseOn = 0;
        }
        if (next != board.Situation)
        {
            if (next == Situation.Turning)
            {
                board.PullSign = board.Random.NextFloat() < 0.5f ? -1f : 1f;
            }
            board.Situation = next;
            board.SituationSince = now;
        }
    }
}
