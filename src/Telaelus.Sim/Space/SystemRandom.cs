using System;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Space;

/// <summary>What a stream of a system's random numbers is for.</summary>
public enum SystemStream
{
    Layout = 1,
    Look,
    Rocks,
    Patrol
}

/// <summary>
/// The random numbers a system is made from: a SplitMix64 stream (<see cref="AiRandom"/>) behind
/// <see cref="Random"/>'s methods. .NET may change its own seeded sequence between versions, which
/// would move every planet; this one is ours. Each use of a system's seed has its own stream, so
/// drawing more in one changes no other. Every draw is overridden, so none falls back to .NET's.
/// </summary>
public sealed class SystemRandom : Random
{
    private AiRandom _stream;

    public SystemRandom(ulong state)
    {
        _stream = new AiRandom(state);
    }

    /// <summary>A system's stream for a use and, where there are several, the planet's or field's index.</summary>
    public static SystemRandom For(SystemKey key, SystemStream use, int index = 0)
    {
        return new SystemRandom((ulong)(uint)key.ContentSeed << 32 | (uint)use << 16 | (ushort)index);
    }

    public override int Next() => Next(int.MaxValue);

    public override int Next(int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxValue);
        return (int)Below((ulong)maxValue);
    }

    public override int Next(int minValue, int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minValue, maxValue);
        return (int)(minValue + (long)Below((ulong)((long)maxValue - minValue)));
    }

    public override long NextInt64() => NextInt64(long.MaxValue);

    public override long NextInt64(long maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxValue);
        return (long)Below((ulong)maxValue);
    }

    public override long NextInt64(long minValue, long maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minValue, maxValue);
        return unchecked(minValue + (long)Below((ulong)(maxValue - minValue)));
    }

    /// <summary>From 0 up to (not including) 1, in steps of 2^-53.</summary>
    public override double NextDouble() => (_stream.Next() >> 11) * (1.0 / (1UL << 53));

    /// <summary>From 0 up to (not including) 1, in steps of 2^-24.</summary>
    public override float NextSingle() => _stream.NextFloat();

    public override void NextBytes(byte[] buffer) => NextBytes(buffer.AsSpan());

    public override void NextBytes(Span<byte> buffer)
    {
        for (int i = 0; i < buffer.Length; i++)
        {
            buffer[i] = (byte)(_stream.Next() >> 56);
        }
    }

    protected override double Sample() => NextDouble();

    // From 0 up to (not including) n: the high half of the product, so it is even across the range.
    private ulong Below(ulong n) => Math.BigMul(_stream.Next(), n, out _);
}
