using Telaelus.Sim.Space;

namespace Telaelus.Sim.Sessions;

/// <summary>Where a new game starts: on the planet (the game as played), or in space over it.</summary>
public enum GameStart
{
    Planet,
    Space
}

/// <summary>
/// Where a player begins: any system, any landable planet in it (by index), and on that planet or in
/// space over it. Says nothing about how it was chosen; <see cref="Session.New"/> uses it as given.
/// </summary>
public sealed record StartPoint(SystemKey System, int Planet, GameStart Start = GameStart.Planet);
