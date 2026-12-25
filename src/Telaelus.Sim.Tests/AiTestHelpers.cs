using System;
using Godot;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Tests;

/// <summary>
/// A fight in open space, far from the fields and planets: the player's Scout (flown by a script)
/// and a spawned patrol whose leader is the AI ship under test.
/// </summary>
internal sealed class Duel : IDisposable
{
    public const float Tick = 1f / 30f;

    /// <summary>The server seed of every duel's system (its default start), which <see cref="Open"/> is a place in.</summary>
    public const int Seed = 7;

    /// <summary>60 km above the start planet's launch point: no rocks, no planet, and no generated patrol within waking range.</summary>
    public static readonly SpacePos Open = SystemGenerator.LaunchPointOver(SystemGenerator.Layout(StartSystems.Pick(Seed)).DefaultStartPlanet!) + new Vector3(0f, 60_000f, 0f);

    /// <summary>The Patrol, armed as it flies in play; the dogfight is only reachable armed.</summary>
    public static readonly ShipDef Armed = ShipDef.Patrol;

    /// <summary>A Patrol without guns: a grudge makes it flee.</summary>
    public static readonly ShipDef Unarmed = ShipDef.Patrol with
    {
        Armed = false
    };

    public Duel(ShipDef def, SpacePos aiAt, Quaternion aiRotation, Vector3 aiVelocity,
        SpacePos playerAt, Quaternion playerRotation, Vector3 playerVelocity, int ships = 1, float routeSpeed = SystemGenerator.PatrolSpeed)
    {
        System = new StarSystem(Seed);
        System.PlaceShipAtLaunch(ShipDef.Scout);
        System.MoveShip(playerAt, playerRotation, playerVelocity);
        PlayerSpeed = playerVelocity.Length();
        Patrol = System.SpawnPatrol(def, ships, aiAt, aiRotation, aiVelocity, routeSpeed);
        Ai = Patrol.Ships[0];
    }

    public StarSystem System { get; }

    /// <summary>The player's ship (moving it makes a new one, so this always reads the system's).</summary>
    public Ship Player => System.Ship!;

    public Patrol Patrol { get; }

    public AiShip Ai { get; }

    public Ship AiBody => Ai.Ship!;

    /// <summary>The forward speed the player's script holds.</summary>
    public float PlayerSpeed { get; set; }

    /// <summary>The player's turn (pitch, yaw, roll) each tick.</summary>
    public Vector3 PlayerTurn { get; set; }

    /// <summary>Whether the player holds the trigger.</summary>
    public bool PlayerFire { get; set; }

    /// <summary>Gives the whole patrol a grudge against the player.</summary>
    public void Provoke()
    {
        System.Provoke(Ai, Blackboard.PlayerTarget);
    }

    /// <summary>Steps the fight; the player holds its speed and turn.</summary>
    public void Run(float seconds, Action? eachTick = null)
    {
        int ticks = (int)MathF.Round(seconds / Tick);
        for (int i = 0; i < ticks; i++)
        {
            float sweep = Player.Def.TopSpeed / Player.Def.ThrottleSweepSeconds;
            System.Intent = new ShipIntent
            {
                ThrottleChange = Math.Clamp((PlayerSpeed - Player.Throttle) / (sweep * Tick), -1f, 1f),
                Turn = PlayerTurn,
                Fire = PlayerFire
            };
            System.Step(Tick);
            eachTick?.Invoke();
        }
    }

    /// <summary>The three fight angles as the AI ship sees the player.</summary>
    public FightGeometry.Angles Angles => FightGeometry.Measure(AiBody.Position, AiBody.Forward, Player.Position, Player.Forward);

    public void Dispose()
    {
        System.Dispose();
    }

    /// <summary>A rotation whose nose points along a direction, top toward an up.</summary>
    public static Quaternion Facing(Vector3 forward, Vector3? up = null)
    {
        return CruiseDrive.LookRotation(forward.Normalized(), up ?? Vector3.Up);
    }
}
