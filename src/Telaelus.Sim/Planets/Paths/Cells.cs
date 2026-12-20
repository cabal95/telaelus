using System;
using System.Collections.Generic;

namespace Telaelus.Sim.Planets.Paths;

/// <summary>Fine-cell helpers shared by the path code: packed keys, the steps a path takes, and octile distance.</summary>
public static class Cells
{
    private static readonly (int Dx, int Dz)[] AllSteps =
    {
        (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)
    };

    /// <summary>The 8 steps a path may take: the 4 edges first, then the 4 diagonals.</summary>
    public static ReadOnlySpan<(int Dx, int Dz)> Steps => AllSteps;

    /// <summary>The 4 steps across a cell's edges.</summary>
    public static ReadOnlySpan<(int Dx, int Dz)> Edges => AllSteps.AsSpan(0, 4);

    /// <summary>A fine cell as one key.</summary>
    public static long Key(int x, int z)
    {
        return ((long)x << 32) | (uint)z;
    }

    /// <summary>The cell a <see cref="Key"/> was made from.</summary>
    public static (int X, int Z) FromKey(long key)
    {
        return ((int)(key >> 32), (int)(uint)key);
    }

    /// <summary>Hashes cell keys well; use it for any set or table keyed by <see cref="Key"/>.</summary>
    public static IEqualityComparer<long> Comparer => KeyComparer.Instance;

    /// <summary>The octile distance across a step of dx by dz cells (straight steps 1, diagonal steps the square root of 2).</summary>
    public static float Octile(int dx, int dz)
    {
        int low = Math.Min(dx, dz);
        int high = Math.Max(dx, dz);
        return high - low + low * MathF.Sqrt(2f);
    }

    /// <summary>
    /// Hashes a packed cell key by mixing its bits: a long's own hash folds its halves together
    /// (x XOR z), which gives nearby cells the same few hashes.
    /// </summary>
    private sealed class KeyComparer : IEqualityComparer<long>
    {
        public static readonly KeyComparer Instance = new();

        public bool Equals(long a, long b)
        {
            return a == b;
        }

        public int GetHashCode(long key)
        {
            ulong mixed = (ulong)key * 0x9E3779B97F4A7C15UL;
            return (int)(mixed >> 32);
        }
    }
}
