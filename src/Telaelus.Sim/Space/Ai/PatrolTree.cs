namespace Telaelus.Sim.Space.Ai;

/// <summary>
/// The patrol ship's brain. Ticked from the root every <see cref="TickTicks"/> sim ticks; each
/// action sets the pilot's goal and runs on until a higher branch takes over:
/// <code>
/// ? Patrol
/// |- -> Grudge
/// |    |- HasGrudge                  attacked in the last 60 s (or a wingmate was)
/// |    |- TargetInSensorRange        4 km
/// |    '- ? Respond
/// |         |- -> Flee               CantFight (! Armed, or hull under 30%): full throttle away
/// |         '- ? Fight
/// |              |- -> Defend        Defensive: break turn and jink, reversing every 4 s
/// |              |- -> Turn          Turning: tighten, then pull out of the circle's plane
/// |              |- -> Attack        Offensive: lag pursuit to its tail
/// |              '- SetUp            Neutral: pass, then turn onto its tail
/// |- -> Return                       OffRoute (over 1 km from its place): fly back
/// '- FollowRoute                     keep its place along the loop
/// </code>
/// </summary>
public static class PatrolTree
{
    /// <summary>Sim ticks between tree ticks (ten times a second); the pilot runs every tick.</summary>
    public const int TickTicks = 3;

    /// <summary>A ship farther than this from its place on the loop is off its route (m).</summary>
    public const float OffRouteDistance = 1_000f;

    /// <summary>An armed ship with less than this share of its hull leaves the fight.</summary>
    public const float FleeHullShare = 0.3f;

    public static BehaviorTree<AiShip> Tree { get; } = Build();

    private static BehaviorTree<AiShip> Build()
    {
        var root = new Selector<AiShip>("Patrol",
            new Sequence<AiShip>("Grudge",
                new Condition<AiShip>("HasGrudge", ai => ai.Board.HasGrudge(ai.System.Time)),
                new Condition<AiShip>("TargetInSensorRange", AiSenses.TargetInSensorRange),
                new Selector<AiShip>("Respond",
                    new Sequence<AiShip>("Flee",
                        new Selector<AiShip>("CantFight",
                            new Invert<AiShip>(new Condition<AiShip>("Armed", ai => ai.Def.Armed)),
                            new Condition<AiShip>("HullLow", ai => ai.Hull < ai.Def.Hull * ai.Settings.FleeHullShare)),
                        Goal("Flee", GoalKind.Flee)),
                    new Selector<AiShip>("Fight",
                        new Sequence<AiShip>("Defend",
                            new Condition<AiShip>("Defensive", ai => ai.Board.Situation == Situation.Defensive),
                            Goal("Evade", GoalKind.Evade)),
                        new Sequence<AiShip>("Turn",
                            new Condition<AiShip>("Turning", ai => ai.Board.Situation == Situation.Turning),
                            Goal("BreakCircle", GoalKind.BreakCircle)),
                        new Sequence<AiShip>("Attack",
                            new Condition<AiShip>("Offensive", ai => ai.Board.Situation == Situation.Offensive),
                            Goal("Pursue", GoalKind.Pursue)),
                        Goal("SetUp", GoalKind.SetUp)))),
            new Sequence<AiShip>("Return",
                new Condition<AiShip>("OffRoute", ai => AiPilot.DistanceFromStation(ai) > OffRouteDistance),
                Goal("Return", GoalKind.Follow)),
            Goal("FollowRoute", GoalKind.Follow));
        return new BehaviorTree<AiShip>("Patrol", root);
    }

    private static Act<AiShip> Goal(string name, GoalKind goal)
    {
        return new Act<AiShip>(name, ai =>
        {
            ai.Board.Goal = goal;
            return NodeStatus.Running;
        });
    }
}
