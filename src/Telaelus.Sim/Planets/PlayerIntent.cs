using Godot;

namespace Telaelus.Sim.Planets;

/// <summary>
/// Per-tick player input, produced by the presentation and consumed by the
/// simulation. This is the seam that later becomes a networked command: the
/// sim never reads devices, it only reads intent. Walking to a point is a command
/// (<see cref="Simulation.WalkTo"/>); steering (a controller's stick) is intent.
/// </summary>
public struct PlayerIntent
{
    /// <summary>True while the player is holding the harvest input.</summary>
    public bool Harvest;

    /// <summary>
    /// The way the player is steered on the ground (x and z), or zero for none. Only its direction
    /// counts: a steered player moves at their one speed. Steering ends a walk to a point.
    /// </summary>
    public Vector2 Move;
}
