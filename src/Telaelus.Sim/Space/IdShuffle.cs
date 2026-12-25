namespace Telaelus.Sim.Space;

/// <summary>
/// Shuffles the 65,536 system ids by a server seed: a four-round Feistel network on the id's two
/// bytes, so every id goes to a different one and back. A salt gives each use its own shuffle.
/// </summary>
public static class IdShuffle
{
    private const int Rounds = 4;

    public static ushort Forward(int serverSeed, uint salt, ushort id)
    {
        int left = id >> 8;
        int right = id & 0xFF;
        for (int round = 0; round < Rounds; round++)
        {
            (left, right) = (right, left ^ RoundByte(serverSeed, salt, round, right));
        }
        return (ushort)(left << 8 | right);
    }

    /// <summary>The id <see cref="Forward"/> takes to a shuffled one.</summary>
    public static ushort Back(int serverSeed, uint salt, ushort shuffled)
    {
        int left = shuffled >> 8;
        int right = shuffled & 0xFF;
        for (int round = Rounds - 1; round >= 0; round--)
        {
            (left, right) = (right ^ RoundByte(serverSeed, salt, round, left), left);
        }
        return (ushort)(left << 8 | right);
    }

    private static int RoundByte(int serverSeed, uint salt, int round, int half)
    {
        unchecked
        {
            uint h = (uint)serverSeed * 0x9E3779B1u ^ salt * 0x27D4EB2Fu ^ (uint)(round + 1) * 0x85EBCA77u ^ (uint)half * 0xC2B2AE3Du;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return (int)(h & 0xFF);
        }
    }
}
