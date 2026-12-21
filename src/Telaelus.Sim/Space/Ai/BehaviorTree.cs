using System;
using System.Collections.Generic;

namespace Telaelus.Sim.Space.Ai;

/// <summary>What a node says after a tick: done well, done badly, or still under way.</summary>
public enum NodeStatus
{
    Success,
    Failure,
    Running
}

/// <summary>
/// One tick of a tree: the agent it runs for, and what the tick did (the nodes it visited and the
/// path of names to the action that ran). A tree keeps no state of its own between ticks, so one
/// tree serves every agent; the agent's blackboard is its memory.
/// </summary>
public sealed class TreeTick<T>
{
    private readonly List<string> _path = new();

    internal TreeTick(T agent)
    {
        Agent = agent;
    }

    public T Agent { get; }

    /// <summary>The nodes this tick visited (the tree's cost, the same on every machine).</summary>
    public int Visits { get; internal set; }

    /// <summary>
    /// The path of names below the root to the action that ran last ("Engage/Fight/Attack/Pursue"),
    /// the action's own name left off when it repeats its parent's ("Flee", not "Flee/Flee"); ""
    /// when none ran.
    /// </summary>
    public string Branch { get; internal set; } = "";

    internal void Enter(string name)
    {
        _path.Add(name);
    }

    internal void Leave()
    {
        _path.RemoveAt(_path.Count - 1);
    }

    internal void Ran(string name)
    {
        var names = new List<string>(_path.Count);
        for (int i = 1; i < _path.Count; i++)
        {
            names.Add(_path[i]);
        }
        if (names.Count == 0 || names[^1] != name)
        {
            names.Add(name);
        }
        Branch = string.Join("/", names);
    }
}

/// <summary>A node of a behavior tree over agents of type <typeparamref name="T"/>.</summary>
public abstract class Node<T>
{
    protected Node(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public NodeStatus Tick(TreeTick<T> tick)
    {
        tick.Visits++;
        return Run(tick);
    }

    protected abstract NodeStatus Run(TreeTick<T> tick);
}

/// <summary>Tries its children in order and returns the first answer that is not Failure: "the first plan that works".</summary>
public sealed class Selector<T> : Node<T>
{
    private readonly Node<T>[] _children;

    public Selector(string name, params Node<T>[] children) : base(name)
    {
        _children = children;
    }

    protected override NodeStatus Run(TreeTick<T> tick)
    {
        tick.Enter(Name);
        try
        {
            foreach (Node<T> child in _children)
            {
                NodeStatus status = child.Tick(tick);
                if (status != NodeStatus.Failure)
                {
                    return status;
                }
            }
            return NodeStatus.Failure;
        }
        finally
        {
            tick.Leave();
        }
    }
}

/// <summary>Runs its children in order and returns the first answer that is not Success: "every step in turn".</summary>
public sealed class Sequence<T> : Node<T>
{
    private readonly Node<T>[] _children;

    public Sequence(string name, params Node<T>[] children) : base(name)
    {
        _children = children;
    }

    protected override NodeStatus Run(TreeTick<T> tick)
    {
        tick.Enter(Name);
        try
        {
            foreach (Node<T> child in _children)
            {
                NodeStatus status = child.Tick(tick);
                if (status != NodeStatus.Success)
                {
                    return status;
                }
            }
            return NodeStatus.Success;
        }
        finally
        {
            tick.Leave();
        }
    }
}

/// <summary>A test of the agent: Success when it holds, Failure when not, at once.</summary>
public sealed class Condition<T> : Node<T>
{
    private readonly Func<T, bool> _test;

    public Condition(string name, Func<T, bool> test) : base(name)
    {
        _test = test;
    }

    protected override NodeStatus Run(TreeTick<T> tick)
    {
        return _test(tick.Agent) ? NodeStatus.Success : NodeStatus.Failure;
    }
}

/// <summary>Something the agent does (for a ship, the pilot's goal); it says how it went, usually Running.</summary>
public sealed class Act<T> : Node<T>
{
    private readonly Func<T, NodeStatus> _act;

    public Act(string name, Func<T, NodeStatus> act) : base(name)
    {
        _act = act;
    }

    protected override NodeStatus Run(TreeTick<T> tick)
    {
        tick.Ran(Name);
        return _act(tick.Agent);
    }
}

/// <summary>Swaps its child's Success and Failure (Running stays): "not". Its name in a drawing is "!".</summary>
public sealed class Invert<T> : Node<T>
{
    private readonly Node<T> _child;

    public Invert(Node<T> child) : base("!" + child.Name)
    {
        _child = child;
    }

    protected override NodeStatus Run(TreeTick<T> tick)
    {
        return _child.Tick(tick) switch
        {
            NodeStatus.Success => NodeStatus.Failure,
            NodeStatus.Failure => NodeStatus.Success,
            _ => NodeStatus.Running
        };
    }
}

/// <summary>
/// Lets its child run at most once per some seconds of the agent's clock, failing in between: the
/// agent keeps the time it last ran (read and written through the two functions), so the tree
/// stays free of state.
/// </summary>
public sealed class Cooldown<T> : Node<T>
{
    private readonly Node<T> _child;
    private readonly double _seconds;
    private readonly Func<T, double> _now;
    private readonly Func<T, double> _last;
    private readonly Action<T, double> _setLast;

    public Cooldown(Node<T> child, double seconds, Func<T, double> now, Func<T, double> last, Action<T, double> setLast)
        : base("Cooldown(" + child.Name + ")")
    {
        _child = child;
        _seconds = seconds;
        _now = now;
        _last = last;
        _setLast = setLast;
    }

    protected override NodeStatus Run(TreeTick<T> tick)
    {
        double now = _now(tick.Agent);
        if (now - _last(tick.Agent) < _seconds)
        {
            return NodeStatus.Failure;
        }
        NodeStatus status = _child.Tick(tick);
        if (status != NodeStatus.Failure)
        {
            _setLast(tick.Agent, now);
        }
        return status;
    }
}

/// <summary>A named tree: its root, ticked from the top every time.</summary>
public sealed class BehaviorTree<T>
{
    public BehaviorTree(string name, Node<T> root)
    {
        Name = name;
        Root = root;
    }

    public string Name { get; }

    public Node<T> Root { get; }

    /// <summary>Ticks the tree once for an agent from its root; the tick says what ran and what it cost.</summary>
    public TreeTick<T> Tick(T agent)
    {
        var tick = new TreeTick<T>(agent);
        Root.Tick(tick);
        return tick;
    }
}
