namespace Telaelus.Sim.Space;

/// <summary>
/// Which solar system: a server's seed and the system's id on it. The pair always gives the same
/// system (<see cref="SystemGenerator"/>) and the same name. No id is special.
/// </summary>
public readonly record struct SystemKey(int ServerSeed, ushort Id)
{
    /// <summary>How many systems a server has.</summary>
    public const int Count = ushort.MaxValue + 1;

    /// <summary>
    /// The seed everything in the system is drawn from. Every step of the hash is one to one in the
    /// id, so no two of a server's systems share one.
    /// </summary>
    public int ContentSeed
    {
        get
        {
            unchecked
            {
                uint h = (uint)ServerSeed * 0x9E3779B1u ^ Id * 0x85EBCA77u ^ 0x51A7E0B5u;
                h ^= h >> 15;
                h *= 0x2C1B3C6Du;
                h ^= h >> 12;
                h *= 0x297A2D39u;
                h ^= h >> 15;
                return (int)h;
            }
        }
    }

    /// <summary>The system's name, unique on its server ("Amber Reach"). For showing and typing only: saves and code hold the id.</summary>
    public string Name => SystemNames.Of(ServerSeed, Id);

    /// <summary>The system with a name on a server, ignoring case; false when none has it.</summary>
    public static bool TryFind(int serverSeed, string name, out SystemKey key)
    {
        ushort? id = SystemNames.IdOf(serverSeed, name);
        key = new SystemKey(serverSeed, id ?? 0);
        return id is not null;
    }

    /// <summary>The name with the server seed and id, for debugging: "Amber Reach (3:41207)".</summary>
    public override string ToString() => $"{Name} ({ServerSeed}:{Id})";
}
