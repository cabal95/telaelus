using System;

namespace Telaelus.Sim;

/// <summary>
/// Accumulates real frame time and releases it in fixed-size steps, so the
/// simulation advances at a constant rate no matter the render framerate.
/// This is the backbone of a deterministic-feeling, network-ready sim.
/// </summary>
public sealed class SimClock
{
    /// <summary>Seconds per simulation step.</summary>
    public double FixedDelta { get; }

    private double _accumulator;

    /// <summary>How many times as fast as real time the sim runs: each frame feeds it this many times the frame's time, in more fixed steps (never longer ones).</summary>
    public double Speed { get; set; } = 1.0;

    public SimClock(double ticksPerSecond)
    {
        FixedDelta = 1.0 / ticksPerSecond;
    }

    /// <summary>
    /// Feed elapsed real time; returns how many fixed steps to run this frame.
    /// </summary>
    public int Advance(double realDelta)
    {
        _accumulator += realDelta * Speed;

        // Clamp so a long stall (breakpoint, hitch) cannot trigger a runaway
        // catch-up loop ("spiral of death"); a faster speed may take proportionally more steps.
        double max = FixedDelta * 8 * Math.Max(1.0, Speed);
        if (_accumulator > max)
        {
            _accumulator = max;
        }

        int steps = 0;
        while (_accumulator >= FixedDelta)
        {
            _accumulator -= FixedDelta;
            steps++;
        }
        return steps;
    }

    /// <summary>
    /// Fraction into the next pending step [0, 1). Reserved for presentation
    /// interpolation later so motion stays smooth above the tick rate.
    /// </summary>
    public float Alpha => (float)(_accumulator / FixedDelta);
}
