using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Telaelus.Sim.Space.Ai;

/// <summary>The parts of the AI that are timed apart.</summary>
public enum AiLayer
{
    /// <summary>Who is in range, and the fight's situation.</summary>
    Senses,

    /// <summary>The behavior trees.</summary>
    Tree,

    /// <summary>Steering and the controller, its ray casts apart.</summary>
    Pilot,

    /// <summary>Leading the target and deciding to fire.</summary>
    Gunner,

    /// <summary>The pilots' avoidance ray casts.</summary>
    Rays
}

/// <summary>One second's numbers (or a bench's whole run) for one tree.</summary>
public sealed record TreeWindow(string Name, long Ticks, long NodeVisits, int MaxNodes)
{
    public double NodesPerTick => Ticks > 0 ? NodeVisits / (double)Ticks : 0.0;
}

/// <summary>One second of AI work: what was awake, the trees' ticks and node visits, and each layer's time per sim tick.</summary>
public sealed record AiWindow
{
    public required long SessionTick { get; init; }
    public required int SimTicks { get; init; }
    public required int Awake { get; init; }
    public required int Ships { get; init; }
    public required IReadOnlyList<TreeWindow> Trees { get; init; }

    /// <summary>Each layer's average microseconds per sim tick (by <see cref="AiLayer"/>); zeros when timing is off.</summary>
    public required double[] AverageMicros { get; init; }

    /// <summary>Each layer's largest microseconds in one sim tick.</summary>
    public required double[] MaxMicros { get; init; }

    /// <summary>The whole AI's largest microseconds in one sim tick.</summary>
    public required double MaxTickMicros { get; init; }

    /// <summary>The whole AI's average microseconds per sim tick.</summary>
    public double TotalMicros
    {
        get
        {
            double sum = 0;
            foreach (double micros in AverageMicros)
            {
                sum += micros;
            }
            return sum;
        }
    }
}

/// <summary>
/// What the AI costs. Node visits are always counted: they are the same on every machine, so tests
/// hold them to a budget. Time is measured only while <see cref="Timing"/> is on, with a
/// <see cref="Stopwatch"/> around each layer; nothing in the sim reads it, so turning it on changes
/// nothing the ships do. Numbers gather into one-second windows (<see cref="LastSecond"/>) and into
/// running totals.
/// </summary>
public sealed class AiStats
{
    /// <summary>Sim ticks in a window.</summary>
    public const int WindowTicks = 30;

    private static readonly int LayerCount = Enum.GetValues<AiLayer>().Length;
    private static readonly double MicrosPerTimestamp = 1_000_000.0 / Stopwatch.Frequency;

    private readonly Dictionary<string, (long Ticks, long Visits, int Max)> _trees = new();
    private readonly Dictionary<string, (long Ticks, long Visits, int Max)> _windowTrees = new();
    private readonly long[] _tick = new long[LayerCount];
    private readonly double[] _windowSum = new double[LayerCount];
    private readonly double[] _windowMax = new double[LayerCount];
    private double _windowMaxTick;
    private int _windowTicks;

    /// <summary>Whether the layers are timed (the debug overlay, <c>--ai-timing</c>, the bench).</summary>
    public bool Timing { get; set; }

    /// <summary>The last whole second's numbers; null before the first.</summary>
    public AiWindow? LastSecond { get; private set; }

    /// <summary>Each layer's microseconds in the last sim tick (by <see cref="AiLayer"/>), for a bench's percentiles.</summary>
    public double[] LastTickMicros { get; } = new double[LayerCount];

    /// <summary>Every tree tick so far, by tree name: ticks, node visits, and the most nodes one tick visited.</summary>
    public IReadOnlyList<TreeWindow> Totals
    {
        get
        {
            var list = new List<TreeWindow>();
            foreach ((string name, (long ticks, long visits, int max)) in _trees)
            {
                list.Add(new TreeWindow(name, ticks, visits, max));
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            return list;
        }
    }

    /// <summary>Forgets the running totals (a bench's warm-up).</summary>
    public void ResetTotals()
    {
        _trees.Clear();
    }

    /// <summary>A timestamp to time a layer from, or 0 while timing is off.</summary>
    internal long Start() => Timing ? Stopwatch.GetTimestamp() : 0;

    /// <summary>Adds the time since a <see cref="Start"/> to a layer.</summary>
    internal void Stop(AiLayer layer, long started)
    {
        if (Timing)
        {
            _tick[(int)layer] += Stopwatch.GetTimestamp() - started;
        }
    }

    /// <summary>Moves time from one layer to another (the pilot's ray casts out of the pilot).</summary>
    internal void Move(AiLayer from, AiLayer to, long timestamps)
    {
        _tick[(int)from] -= timestamps;
        _tick[(int)to] += timestamps;
    }

    /// <summary>A tree ticked and visited this many nodes.</summary>
    internal void TreeTicked(string tree, int visits)
    {
        Add(_trees, tree, visits);
        Add(_windowTrees, tree, visits);
    }

    private static void Add(Dictionary<string, (long Ticks, long Visits, int Max)> into, string tree, int visits)
    {
        into.TryGetValue(tree, out (long Ticks, long Visits, int Max) was);
        into[tree] = (was.Ticks + 1, was.Visits + visits, Math.Max(was.Max, visits));
    }

    /// <summary>Closes a sim tick: its layer times join the window, which closes every <see cref="WindowTicks"/>.</summary>
    internal void EndTick(long sessionTick, int awake, int ships)
    {
        double total = 0;
        for (int i = 0; i < LayerCount; i++)
        {
            double micros = _tick[i] * MicrosPerTimestamp;
            _tick[i] = 0;
            LastTickMicros[i] = micros;
            _windowSum[i] += micros;
            _windowMax[i] = Math.Max(_windowMax[i], micros);
            total += micros;
        }
        _windowMaxTick = Math.Max(_windowMaxTick, total);
        _windowTicks++;
        if (_windowTicks < WindowTicks)
        {
            return;
        }
        var trees = new List<TreeWindow>();
        foreach ((string name, (long ticks, long visits, int max)) in _windowTrees)
        {
            trees.Add(new TreeWindow(name, ticks, visits, max));
        }
        trees.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        var average = new double[LayerCount];
        for (int i = 0; i < LayerCount; i++)
        {
            average[i] = _windowSum[i] / _windowTicks;
        }
        LastSecond = new AiWindow
        {
            SessionTick = sessionTick,
            SimTicks = _windowTicks,
            Awake = awake,
            Ships = ships,
            Trees = trees,
            AverageMicros = average,
            MaxMicros = (double[])_windowMax.Clone(),
            MaxTickMicros = _windowMaxTick
        };
        _windowTrees.Clear();
        Array.Clear(_windowSum);
        Array.Clear(_windowMax);
        _windowMaxTick = 0;
        _windowTicks = 0;
    }
}
