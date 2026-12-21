using System.Collections.Generic;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Tests;

/// <summary>The generic behavior tree: how each node answers, and how a tree ticked from the root reacts.</summary>
public class BehaviorTreeTests
{
    private sealed class Agent
    {
        public bool Danger;
        public bool Armed;
        public double Clock;
        public double LastShout = double.MinValue;
        public readonly List<string> Ran = new();
    }

    private static Act<Agent> Do(string name, NodeStatus status = NodeStatus.Running)
    {
        return new Act<Agent>(name, a =>
        {
            a.Ran.Add(name);
            return status;
        });
    }

    [Fact]
    public void Selector_StopsAtTheFirstChildThatDoesNotFail()
    {
        var tree = new BehaviorTree<Agent>("T", new Selector<Agent>("Root",
            Do("A", NodeStatus.Failure),
            Do("B", NodeStatus.Running),
            Do("C", NodeStatus.Success)));
        var agent = new Agent();

        TreeTick<Agent> tick = tree.Tick(agent);

        Assert.Equal(new[] { "A", "B" }, agent.Ran);
        Assert.Equal("B", tick.Branch);
        Assert.Equal(3, tick.Visits);
    }

    [Fact]
    public void Sequence_StopsAtTheFirstChildThatDoesNotSucceed()
    {
        var sequence = new Sequence<Agent>("Steps",
            Do("A", NodeStatus.Success),
            Do("B", NodeStatus.Failure),
            Do("C", NodeStatus.Success));
        var tree = new BehaviorTree<Agent>("T", new Selector<Agent>("Root", sequence, Do("Fallback")));
        var agent = new Agent();

        tree.Tick(agent);

        Assert.Equal(new[] { "A", "B", "Fallback" }, agent.Ran);
    }

    [Fact]
    public void Running_CarriesUpThroughTheTree()
    {
        var tree = new BehaviorTree<Agent>("T", new Sequence<Agent>("Root",
            new Sequence<Agent>("Inner", Do("Go", NodeStatus.Running)),
            Do("Never")));

        TreeTick<Agent> tick = tree.Tick(new Agent());

        Assert.Equal("Inner/Go", tick.Branch);
    }

    [Fact]
    public void AHigherBranch_TakesOver_TheTickItsConditionComesTrue()
    {
        var tree = new BehaviorTree<Agent>("T", new Selector<Agent>("Root",
            new Sequence<Agent>("Flee", new Condition<Agent>("Danger", a => a.Danger), Do("Flee")),
            Do("Wander")));
        var agent = new Agent();

        Assert.Equal("Wander", tree.Tick(agent).Branch);
        agent.Danger = true;
        Assert.Equal("Flee", tree.Tick(agent).Branch);
        agent.Danger = false;
        Assert.Equal("Wander", tree.Tick(agent).Branch);
    }

    [Fact]
    public void Invert_SwapsSuccessAndFailure()
    {
        var tree = new BehaviorTree<Agent>("T", new Selector<Agent>("Root",
            new Sequence<Agent>("Run", new Invert<Agent>(new Condition<Agent>("Armed", a => a.Armed)), Do("Run")),
            Do("Fight")));
        var agent = new Agent();

        Assert.Equal("Run", tree.Tick(agent).Branch);
        agent.Armed = true;
        Assert.Equal("Fight", tree.Tick(agent).Branch);
    }

    [Fact]
    public void Cooldown_LetsItsChildRunOncePerPeriod()
    {
        var shout = new Cooldown<Agent>(Do("Shout"), 1.0, a => a.Clock, a => a.LastShout, (a, t) => a.LastShout = t);
        var tree = new BehaviorTree<Agent>("T", new Selector<Agent>("Root", shout, Do("Idle")));
        var agent = new Agent();

        var branches = new List<string>();
        for (int i = 0; i < 25; i++)
        {
            agent.Clock = i * 0.1;
            branches.Add(tree.Tick(agent).Branch);
        }

        Assert.Equal(3, branches.FindAll(b => b == "Shout").Count);
        Assert.Equal("Shout", branches[0]);
        Assert.Equal("Shout", branches[10]);
        Assert.Equal("Shout", branches[20]);
    }
}
