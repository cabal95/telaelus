using System;
using System.Collections.Generic;

namespace Telaelus.Bots.Bot;

/// <summary>
/// A bot's pace and thresholds. The defaults are the base values; <see cref="Drawn"/> scales each
/// threshold once per run by a factor from the bot seed's Thresholds stream.
/// </summary>
public sealed record BotSettings
{
    /// <summary>
    /// Game seconds between thinks: 5, with <see cref="ThinkWhenIdle"/>, plays as well as thinking
    /// every second (2612112318-think-when-idle) for about a quarter less think time.
    /// </summary>
    public double ThinkSeconds { get; init; } = 5;

    public int ActionsPerThink { get; init; } = 5;

    /// <summary>
    /// Whether the bot thinks as soon as the player's walk ends, instead of standing idle to the end
    /// of the interval; such a think acts in proportion to the time it ran (at least once).
    /// </summary>
    public bool ThinkWhenIdle { get; init; } = true;

    public double StallMinutes { get; init; } = 60;

    public double OverbuildMinutes { get; init; } = 5;

    /// <summary>How full a collector's buffer is before the bot walks over to collect it by hand.</summary>
    public double HandCollectFraction { get; init; } = 0.5;

    public double CollectorsPerTruck { get; init; } = 3;

    public double HeadroomFraction { get; init; } = 0.1;

    public int ShedLimit { get; init; } = 3;

    public double ShedWindowMinutes { get; init; } = 10;

    public double BrownoutToleranceMinutes { get; init; } = 2;

    public int StorageLookahead { get; init; } = 3;

    /// <summary>How far from the HQ the player explores for something not yet found or not yet reachable, in map cells.</summary>
    public int MaxExploreRadius { get; init; } = 320;

    /// <summary>The most extra makers or extractors throughput adds for one resource.</summary>
    public int MaxMakersPerResource { get; init; } = 8;

    /// <summary>Game minutes spent exploring for a resource that another option can replace before falling back to that option.</summary>
    public double FallbackSearchMinutes { get; init; } = 20;

    /// <summary>
    /// Game hours an Outpost is taken to cost before its first field gives anything (research,
    /// building it, and its Relays), when a deep site the network reaches is weighed against it.
    /// </summary>
    public double OutpostSetupHours { get; init; } = 0.5;

    /// <summary>Game minutes a deep building on a motherlode keeps its yield before it may switch to a more needed one.</summary>
    public double DeepSwitchMinutes { get; init; } = 60;

    /// <summary>The factor each threshold was scaled by (1 for the base settings), by name.</summary>
    public IReadOnlyDictionary<string, double> Factors { get; init; } =
        new Dictionary<string, double>();

    /// <summary>The base settings thinking every <paramref name="thinkSeconds"/>, acting as often per game hour as at one second.</summary>
    public static BotSettings AtCadence(double thinkSeconds)
    {
        return new BotSettings
        {
            ThinkSeconds = thinkSeconds,
            ActionsPerThink = Math.Max(1, (int)Math.Round(thinkSeconds))
        };
    }

    /// <summary>These settings with each threshold scaled by a factor drawn from the bot seed, in a fixed order.</summary>
    public BotSettings Drawn(BotRandom random)
    {
        var factors = new Dictionary<string, double>();
        double Draw(string name)
        {
            double factor = random.ThresholdFactor();
            factors[name] = Math.Round(factor, 4);
            return factor;
        }
        return this with
        {
            OverbuildMinutes = OverbuildMinutes * Draw(nameof(OverbuildMinutes)),
            HandCollectFraction = Math.Min(1, HandCollectFraction * Draw(nameof(HandCollectFraction))),
            CollectorsPerTruck = CollectorsPerTruck * Draw(nameof(CollectorsPerTruck)),
            HeadroomFraction = HeadroomFraction * Draw(nameof(HeadroomFraction)),
            ShedLimit = Math.Max(1, (int)Math.Round(ShedLimit * Draw(nameof(ShedLimit)))),
            ShedWindowMinutes = ShedWindowMinutes * Draw(nameof(ShedWindowMinutes)),
            BrownoutToleranceMinutes = BrownoutToleranceMinutes * Draw(nameof(BrownoutToleranceMinutes)),
            StorageLookahead = Math.Max(1, (int)Math.Round(StorageLookahead * Draw(nameof(StorageLookahead)))),
            Factors = factors
        };
    }
}
