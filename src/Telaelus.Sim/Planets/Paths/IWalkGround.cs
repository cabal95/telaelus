using System.Collections.Generic;

namespace Telaelus.Sim.Planets.Paths;

/// <summary>
/// What a <see cref="WalkGraph"/> asks of the planet it paths over. The graph reads the ground only
/// through this; the planet tells it when cells change (<see cref="WalkGraph.CellsChanged"/>).
/// </summary>
public interface IWalkGround
{
    /// <summary>Whether the player can walk a fine cell: in bounds, its chunk generated, explored, and walkable.</summary>
    bool CanWalk(int x, int z);

    /// <summary>A walkable cell's speed multiplier (a road or bridge's, else its terrain's).</summary>
    float SpeedAt(int x, int z);

    /// <summary>The fastest speed any step can have now: the road speed while any road or bridge exists, else 1.</summary>
    float FastestSpeed { get; }

    /// <summary>Every explored map cell of every generated chunk, chunk by chunk in the order they are stored.</summary>
    IEnumerable<(int MapX, int MapZ)> ExploredMapCells();
}
