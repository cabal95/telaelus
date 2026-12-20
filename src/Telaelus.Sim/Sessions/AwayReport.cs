using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Sessions;

/// <summary>
/// What a planet's catch-up changed (<see cref="Session.CatchUp"/>): the stock before and after,
/// and the planet's events raised during it. The away time and the time caught up are for tests
/// and the snapshot; the "While you were away" summary shows only what changed and happened.
/// </summary>
public sealed class AwayReport
{
    public AwayReport(long awayTicks, int caughtUpTicks, IReadOnlyDictionary<ResourceType, float> before,
        IReadOnlyDictionary<ResourceType, float> after, IReadOnlyList<SimEvent> events)
    {
        AwayTicks = awayTicks;
        CaughtUpTicks = caughtUpTicks;
        StockBefore = before;
        StockAfter = after;
        Events = events;
    }

    /// <summary>Ticks the player was away.</summary>
    public long AwayTicks { get; }

    /// <summary>Ticks the planet stepped: the away time, or <see cref="Session.CatchUpCap"/> when that cut it short.</summary>
    public int CaughtUpTicks { get; }

    public IReadOnlyDictionary<ResourceType, float> StockBefore { get; }

    public IReadOnlyDictionary<ResourceType, float> StockAfter { get; }

    /// <summary>The planet's events during the catch-up, in order.</summary>
    public IReadOnlyList<SimEvent> Events { get; }

    /// <summary>
    /// Each resource whose amount changed by at least one whole unit, rises first, each group
    /// largest first (ties by resource order).
    /// </summary>
    public IReadOnlyList<(ResourceType Type, float Change)> StockChanges
    {
        get
        {
            var changes = new List<(ResourceType Type, float Change)>();
            foreach (ResourceType type in StockBefore.Keys.Union(StockAfter.Keys).OrderBy(t => t))
            {
                float change = StockAfter.GetValueOrDefault(type) - StockBefore.GetValueOrDefault(type);
                if (System.MathF.Abs(change) >= 1f)
                {
                    changes.Add((type, change));
                }
            }
            return changes
                .OrderBy(c => c.Change > 0f ? 0 : 1)
                .ThenByDescending(c => System.MathF.Abs(c.Change))
                .ToList();
        }
    }
}
