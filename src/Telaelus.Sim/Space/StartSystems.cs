using System;

namespace Telaelus.Sim.Space;

/// <summary>
/// The systems players start in when nothing else chooses: the server seed shuffles the ids, and of
/// those with a default start planet (<see cref="SystemLayout.DefaultStartPlanet"/>) player n gets
/// the nth. So every player number has a different system, and a seed always gives the same ones.
/// </summary>
public static class StartSystems
{
    // The shuffle's own constant, so the order has nothing to do with the systems' names.
    private const uint StartSalt = 0x53544152;

    /// <summary>A player's start system on a server, players counted from 0.</summary>
    public static SystemKey Pick(int serverSeed, int player = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(player);
        int left = player;
        for (int i = 0; i < SystemKey.Count; i++)
        {
            var key = new SystemKey(serverSeed, IdShuffle.Forward(serverSeed, StartSalt, (ushort)i));
            if (SystemGenerator.Layout(key).DefaultStartPlanet is not null && left-- == 0)
            {
                return key;
            }
        }
        throw new ArgumentOutOfRangeException(nameof(player), player, "the server has no start system left for this player");
    }
}
