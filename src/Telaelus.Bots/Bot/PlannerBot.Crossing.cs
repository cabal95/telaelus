using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Bot;

/// <summary>
/// Crossing: when something the player needs cannot be reached (a frontier cell the explorer gave
/// up, a field or a building it could not walk to), the bot looks for a bridge toward it, pays for
/// it, and lays it, then tries again what it had given up near it. A frontier cell given up near
/// where an earlier bridge for exploring was aimed asks for none: that bridge did not reach it,
/// and another beside it rarely will.
/// </summary>
public sealed partial class PlannerBot
{
    // Map cells round a new bridge within which given-up frontier cells are tried again.
    private const int RetryRadius = 48;

    // Map cells round an earlier exploring bridge's target within which a given-up frontier cell asks for no crossing.
    private const int BridgedRadius = 24;

    private (int X, int Z)? _crossTarget;

    // Whether the wanted crossing is for a frontier cell the explorer gave up.
    private bool _crossForExplore;

    // The targets of bridges laid for exploring.
    private readonly List<(int X, int Z)> _bridgedFrontier = new();

    // The explored count when a crossing was last looked for and none was found: nothing new to try until it grows.
    private int _noCrossingAt = -1;

    /// <summary>Asks for a crossing toward a map cell, unless one is already wanted.</summary>
    private void RequestCrossing((int X, int Z) mapCell, bool forExplore = false)
    {
        if (_crossTarget is null)
        {
            _crossTarget = mapCell;
            _crossForExplore = forExplore;
        }
    }

    private bool NearBridgedFrontier((int X, int Z) cell)
    {
        return _bridgedFrontier.Any(b => (b.X - cell.X) * (b.X - cell.X) + (b.Z - cell.Z) * (b.Z - cell.Z) <= BridgedRadius * BridgedRadius);
    }

    private void CrossingNeed()
    {
        if (_explorer.TakeGivenUp() is (int, int) givenUp && !NearBridgedFrontier(givenUp))
        {
            RequestCrossing(givenUp, forExplore: true);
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
            if (_crossForExplore)
            {
                _bridgedFrontier.Add(target);
            }
            _crossTarget = null;
            _noCrossingAt = -1;
            _explorer.Retry((Simulation.MapCellOf(span.ToX), Simulation.MapCellOf(span.ToZ)), RetryRadius);
            _unreachable.Clear();
            _skipUntil.Clear();
        }
    }
}
