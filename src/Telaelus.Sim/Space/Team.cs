namespace Telaelus.Sim.Space;

/// <summary>
/// The side a ship is on. The player's ship is <see cref="Player"/>; every patrol is
/// <see cref="Patrols"/> unless an arena gives it another (<see cref="Arena"/>). A ship's bolt on
/// a ship of its own team is no attack, so patrols never start fights with each other; hostility
/// between teams (<see cref="StarSystem.SetHostile"/>) is how an arena starts one.
/// </summary>
public readonly record struct Team(int Id)
{
    public static readonly Team Player = new(0);

    public static readonly Team Patrols = new(1);

    /// <summary>An arena's team, numbered from 0.</summary>
    public static Team Arena(int number) => new(2 + number);

    /// <summary>"Player", "Patrols", or "Arena 1" (an arena's numbered from 1).</summary>
    public override string ToString() => Id switch
    {
        0 => "Player",
        1 => "Patrols",
        _ => $"Arena {Id - 1}"
    };
}
