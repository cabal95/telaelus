using System;
using System.Collections.Generic;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Run;

/// <summary>What a run shows of its progress after a think's steps.</summary>
/// <param name="Progress">The plan's steps done.</param>
/// <param name="Explored">Explored map cells.</param>
/// <param name="Research">The running research's progress (0 with none running).</param>
/// <param name="Builds">Buildings placed or upgraded so far.</param>
/// <param name="Gathered">Each wanted resource's stock, counted up to the amount wanted.</param>
/// <param name="LastMilestone">When the run last reached a milestone, in seconds.</param>
public readonly record struct RunSignals(
    int Progress,
    int Explored,
    float Research,
    int Builds,
    IEnumerable<(ResourceType Type, float Amount)> Gathered,
    double LastMilestone);

/// <summary>
/// Decides when a run has stalled: nothing has moved for the stall time. Exploring new ground,
/// running research, placing a building, a plan step, a milestone, and gathering more of any one
/// wanted resource than ever since the last step or building all count as moving, so a search for
/// a far deposit, a long research on one lab, or a slow hand-harvested chain is not a stall, even
/// while another want (Wood burned as it comes in) falls from its own high.
/// </summary>
public sealed class StallWatch
{
    /// <summary>How much more of one wanted resource must be gathered than ever before to count as progress.</summary>
    private const float GatheredStep = 1f;

    private readonly double _stallSeconds;
    private readonly Dictionary<ResourceType, float> _mostGathered = new();
    private int _lastProgress = -1;
    private int _lastExplored = -1;
    private float _lastResearch = -1f;
    private int _lastBuilds;
    private double _movedAt;

    public StallWatch(double stallSeconds)
    {
        _stallSeconds = stallSeconds;
    }

    /// <summary>Takes the run's signals at <paramref name="time"/> seconds; true once it has stalled.</summary>
    public bool Stalled(double time, RunSignals signals)
    {
        bool built = signals.Builds != _lastBuilds;
        _lastBuilds = signals.Builds;
        if (signals.Progress != _lastProgress || built)
        {
            _mostGathered.Clear();
        }
        bool gathered = false;
        foreach ((ResourceType type, float amount) in signals.Gathered)
        {
            if (amount > _mostGathered.GetValueOrDefault(type) + GatheredStep)
            {
                _mostGathered[type] = amount;
                gathered = true;
            }
        }
        if (signals.Progress != _lastProgress || signals.Explored != _lastExplored || signals.Research != _lastResearch || gathered || built)
        {
            _lastProgress = signals.Progress;
            _lastExplored = signals.Explored;
            _lastResearch = signals.Research;
            _movedAt = time;
        }
        return time - Math.Max(_movedAt, signals.LastMilestone) >= _stallSeconds;
    }
}
