using Telaelus.Sim.Space;

namespace Telaelus.Sim.Sessions;

/// <summary>
/// The ways to choose where a player starts. There is one for now; another (joining a team in a
/// system it knows, say) is another method making a <see cref="StartPoint"/>, and nothing that
/// starts or saves a game changes.
/// </summary>
public static class StartRules
{
    /// <summary>
    /// A system of the player's own (<see cref="StartSystems"/>), on its default start planet. Players
    /// count from 0; a single-player game is player 0. A server seed always gives the same start.
    /// </summary>
    public static StartPoint Default(int serverSeed, int player = 0, GameStart start = GameStart.Planet)
    {
        SystemKey system = StartSystems.Pick(serverSeed, player);
        return new StartPoint(system, SystemGenerator.Layout(system).DefaultStartPlanet!.Index, start);
    }
}
