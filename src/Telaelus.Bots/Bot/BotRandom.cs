using System;

namespace Telaelus.Bots.Bot;

/// <summary>The kinds of choice a bot seed varies, each drawing from its own stream.</summary>
public enum BotStream
{
    Ties = 1,
    Order = 2,
    Thresholds = 3,
    Explore = 4,
    Research = 5
}

/// <summary>
/// A bot seed's randomness: one <see cref="Random"/> per stream, seeded from the bot seed and the
/// stream's number, so drawing from one stream never shifts another. The bot uses no other source.
/// </summary>
public sealed class BotRandom
{
    private readonly Random[] _streams;

    public BotRandom(int botSeed)
    {
        BotSeed = botSeed;
        BotStream[] kinds = Enum.GetValues<BotStream>();
        _streams = new Random[kinds.Length + 1];
        foreach (BotStream kind in kinds)
        {
            _streams[(int)kind] = new Random(unchecked(botSeed * 7919 + (int)kind * 104729));
        }
    }

    public int BotSeed { get; }

    public Random Stream(BotStream kind)
    {
        return _streams[(int)kind];
    }

    /// <summary>A factor from 0.75 to 1.25 for scaling a threshold, drawn from the Thresholds stream.</summary>
    public double ThresholdFactor()
    {
        return 0.75 + Stream(BotStream.Thresholds).NextDouble() * 0.5;
    }

    /// <summary>An index into a list of candidates, drawn from a stream.</summary>
    public int Pick(BotStream kind, int count)
    {
        return count <= 1 ? 0 : Stream(kind).Next(count);
    }
}
