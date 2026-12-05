using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim;

namespace Telaelus.Bots.Bot;

/// <summary>
/// Crossing: when something the player needs cannot be reached (a frontier cell the explorer gave
/// up, a field or a building it could not walk to), the bot looks near the player for a bridge
/// toward it, pays for it, and lays it, then tries everything it had given up again.
/// </summary>
public sealed partial class PlannerBot
{
    // Map cells round a new bridge within which given-up frontier cells are tried again.
    private const int RetryRadius = 48;

    private (int X, int Z)? _crossTarget;

    // The explored count when a crossing was last looked for and none was found: nothing new to try until it grows.
    private int _noCrossingAt = -1;

    /// <summary>Asks for a crossing toward a map cell, unless one is already wanted.</summary>
    private void RequestCrossing((int X, int Z) mapCell)
    {
        _crossTarget ??= mapCell;
    }

    private void CrossingNeed()
    {
        if (_explorer.TakeGivenUp() is (int, int) givenUp)
        {
            RequestCrossing(givenUp);
        }
        if (_crossTarget is not (int X, int Z) target || Sim.ExploredCount == _noCrossingAt)
        {
            return;
        }
        if (Crossing.Find(Sim, target) is not Span span)
        {
            _noCrossingAt = Sim.ExploredCount;
            _crossTarget = null;
            return;
        }
        IReadOnlyList<ResourceAmount> cost = Simulation.BridgeCost(span.Tiles);
        bool short_ = false;
        foreach (ResourceAmount amount in cost.Where(a => Stock(a.Type) < a.Amount - 0.01f))
        {
            short_ = true;
            Demand(amount.Type, amount.Amount);
        }
        if (short_)
        {
            return;
        }
        if (_context.Act("bridge", $"{span.Tiles} tiles at {span.FromX},{span.FromZ}",
            () => Sim.TryLayBridge(span.FromX, span.FromZ, span.ToX, span.ToZ)))
        {
            _context.Recorder.Milestone("Built Bridge", $"toward {target.X},{target.Z}");
            _crossTarget = null;
            _noCrossingAt = -1;
            _explorer.Retry((Simulation.MapCellOf(span.ToX), Simulation.MapCellOf(span.ToZ)), RetryRadius);
            _unreachable.Clear();
            _skipUntil.Clear();
        }
    }
}
