using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Presentation.Space;

/// <summary>
/// Which AI ship the camera rides (space.md, "Riding along"): the ships Tab steps through, and the
/// ship the ride moves on to when the ridden one is destroyed. Presentation only: the sim never
/// knows a ship is ridden.
/// </summary>
public static class RideAlong
{
    /// <summary>The AI ships Tab steps through: awake, whole, and within sensor range of the player's ship, nearest first.</summary>
    public static List<AiShip> Choices(StarSystem system)
    {
        if (system.Ship is not Ship player)
        {
            return new List<AiShip>();
        }
        return system.AiShips
            .Where(ai => ai.Ship is Ship ship && !ai.Destroyed && SpacePos.Distance(ship.Position, player.Position) < AiSenses.SensorRange)
            .OrderBy(ai => SpacePos.Distance(ai.Ship!.Position, player.Position))
            .ThenBy(ai => ai.Id)
            .ToList();
    }

    /// <summary>The ship Tab rides after this one (null is the player's own ship): the next choice, then the player's ship, then the first again.</summary>
    public static AiShip? Step(StarSystem system, AiShip? ridden)
    {
        List<AiShip> choices = Choices(system);
        if (choices.Count == 0)
        {
            return null;
        }
        int at = ridden is null ? -1 : choices.IndexOf(ridden);
        if (ridden is not null && at < 0)
        {
            // The ridden ship left the choices (out of range): start again from the nearest.
            return choices[0];
        }
        return at + 1 < choices.Count ? choices[at + 1] : null;
    }

    /// <summary>
    /// The ship a ride moves on to when the ridden ship is destroyed: the ship whose bolt destroyed
    /// it, if that ship still flies; else the nearest whole AI ship within sensor range of the
    /// wreck; else none (the player's own ship).
    /// </summary>
    public static AiShip? After(StarSystem system, AiShip lost)
    {
        SpacePos? wreck = null;
        int killer = Blackboard.NoTarget;
        foreach (SpaceEffect effect in system.Effects)
        {
            if (effect.Kind == SpaceEffectKind.Destroyed && effect.Struck == lost.TargetId)
            {
                wreck = effect.Position;
                killer = effect.Owner;
            }
        }
        AiShip? shooter = system.AiShips.FirstOrDefault(ai => ai.TargetId == killer && ai != lost);
        if (shooter is { Ship: not null, Destroyed: false })
        {
            return shooter;
        }
        if (wreck is not SpacePos at)
        {
            return null;
        }
        return system.AiShips
            .Where(ai => ai != lost && ai.Ship is Ship ship && !ai.Destroyed && SpacePos.Distance(ship.Position, at) < AiSenses.SensorRange)
            .OrderBy(ai => SpacePos.Distance(ai.Ship!.Position, at))
            .FirstOrDefault();
    }
}
