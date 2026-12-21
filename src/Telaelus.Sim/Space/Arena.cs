using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Space;

/// <summary>
/// The two sides of an arena fight: "2v2", "1v3", and so on, of armed Patrol ships (at most
/// <see cref="PatrolRoute.MaxShips"/> a side); with <see cref="Scout"/> the first side is a single
/// Scout flown by the same AI. <see cref="Chase"/> ("chase") is one Patrol with a Scout on its tail
/// flown by the arena's stand-in for a player (<see cref="AiSettings.Pursuer"/>).
/// </summary>
public sealed record ArenaTeams(int First, int Second, bool Scout = false, bool Chase = false)
{
    /// <summary>The chase: one Patrol (the first side) and a human-like Scout 500 m behind it.</summary>
    public static readonly ArenaTeams ChaseTeams = new(1, 1, Chase: true);

    /// <summary>Reads "2v2" (or "scoutv2", or "2v2" with <paramref name="scout"/>, or "chase"); throws on anything else.</summary>
    public static ArenaTeams Parse(string text, bool scout = false)
    {
        if (text.Trim().Equals("chase", StringComparison.OrdinalIgnoreCase))
        {
            return ChaseTeams;
        }
        string[] sides = text.Trim().ToLowerInvariant().Split('v');
        if (sides.Length == 2 && sides[0] == "scout")
        {
            scout = true;
            sides[0] = "1";
        }
        if (sides.Length != 2 || !int.TryParse(sides[0], out int first) || !int.TryParse(sides[1], out int second)
            || first < 1 || second < 1 || first > PatrolRoute.MaxShips || second > PatrolRoute.MaxShips)
        {
            throw new ArgumentException($"Teams are \"1v1\" to \"{PatrolRoute.MaxShips}v{PatrolRoute.MaxShips}\", \"scoutv2\", or \"chase\": not \"{text}\".");
        }
        return new ArenaTeams(scout ? 1 : first, second, scout);
    }

    public override string ToString() => Chase ? "chase" : Scout ? $"scoutv{Second}" : $"{First}v{Second}";
}

/// <summary>An arena fight set up in a system: its two sides, each a spawned patrol on its own team.</summary>
public sealed class ArenaFight
{
    public required ArenaTeams Teams { get; init; }

    /// <summary>The fight's seed: its placement and its ships' random streams.</summary>
    public required ulong Seed { get; init; }

    /// <summary>The two sides, first then second.</summary>
    public required IReadOnlyList<Patrol> Sides { get; init; }

    /// <summary>Every ship in the fight, the first side's first.</summary>
    public IEnumerable<AiShip> Ships => Sides.SelectMany(side => side.Ships);

    /// <summary>
    /// The side (0 or 1) with ships left in the fight once the other has none; null while both fight
    /// (or neither is left). A ship is out of the fight when destroyed or fleeing (driven off: a
    /// Patrol flees at its top speed, which an equal ship cannot close on).
    /// </summary>
    public int? Winner
    {
        get
        {
            bool first = Sides[0].Ships.Any(InFight);
            bool second = Sides[1].Ships.Any(InFight);
            return first == second ? null : first ? 0 : 1;
        }
    }

    /// <summary>Whether a ship is still in the fight: whole and not fleeing.</summary>
    public static bool InFight(AiShip ai) => !ai.Destroyed && ai.Ship is not null && ai.Board.Goal != Ai.GoalKind.Flee;
}

/// <summary>
/// Sets up arena fights (bots.md, "AI arena"): two teams of armed ships placed
/// <see cref="Separation"/> apart, each with a random heading at the combat speed, enemies from
/// the start. The arena tool and the scenario's <c>spawnFight</c> both use it, so a fight's seed
/// places the same fight in either.
/// </summary>
public static class Arena
{
    /// <summary>How far apart the two teams start (m).</summary>
    public const float Separation = 3_000f;

    /// <summary>
    /// Where the arena tool parks the player's ship, away from the fight (m along the field's up):
    /// far enough that no generated patrol wakes, so only the fight flies.
    /// </summary>
    public const float ParkDistance = 40_000f;

    /// <summary>The arena tool's fight spot: just above Field A's rock box, so rocks are near.</summary>
    public static SpacePos FieldSpot(StarSystem system)
    {
        AsteroidField field = system.Layout.Fields[0];
        return field.Center + field.Rotation * new Vector3(0f, SystemGenerator.FieldSize.Y / 2f + 500f, 0f);
    }

    /// <summary>A fight's seed from the arena's seed and the fight's number.</summary>
    public static ulong FightSeed(int arenaSeed, int fight)
    {
        ulong z = unchecked((ulong)arenaSeed * 0x9E3779B97F4A7C15UL + (ulong)fight * 0xBF58476D1CE4E5B9UL + 0x94D049BB133111EBUL);
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        return z ^ (z >> 31);
    }

    /// <summary>
    /// Places a fight round a point: the sides on a random line through it, each at a random
    /// heading, moving at the combat speed, on two new teams made enemies at once (so each ship's
    /// first look already has a target). Each ship's random stream comes from the seed, its side,
    /// and its slot, so the same seed flies the same way in any system. The first side's ships
    /// fight by <paramref name="firstSettings"/> (the arena's <c>--set</c>), the others by the
    /// defaults; with <paramref name="personality"/> each ship's own drawn round them (the
    /// arena's <c>--plain</c> turns it off).
    /// </summary>
    /// <summary>In a chase, how far behind the Patrol the Scout starts (m), and how much faster (m/s).</summary>
    public const float ChaseDistance = 500f;

    public const float ChaseClosing = 30f;

    public static ArenaFight Place(StarSystem system, ArenaTeams teams, SpacePos center, ulong seed, AiSettings? firstSettings = null, bool personality = true)
    {
        var random = new AiRandom(seed);
        Vector3 axis = random.NextDirection();
        Vector3 chaseHeading = axis;
        int nextTeam = Math.Max(Team.Arena(0).Id, system.Patrols.Select(p => p.Team.Id + 1).DefaultIfEmpty(0).Max());
        var sides = new Patrol[2];
        for (int side = 0; side < 2; side++)
        {
            Vector3 heading = random.NextDirection();
            Vector3 up = FightGeometry.Square(heading, random.NextDirection());
            SpacePos at = center + axis * (side == 0 ? -Separation / 2f : Separation / 2f);
            ShipDef def = side == 0 && teams.Scout || side == 1 && teams.Chase ? ShipDef.Scout : ShipDef.Patrol;
            int count = side == 0 ? teams.First : teams.Second;
            Vector3 velocity = heading * AiPilot.CombatSpeed;
            if (teams.Chase)
            {
                // The Patrol at the center flying along the line; the Scout 500 m behind it on the
                // same heading, closing at 30 m/s.
                heading = chaseHeading;
                up = FightGeometry.Square(heading, up);
                at = side == 0 ? center : center + -heading * ChaseDistance;
                velocity = heading * (AiPilot.CombatSpeed + (side == 1 ? ChaseClosing : 0f));
            }
            Quaternion rotation = CruiseDrive.LookRotation(heading, up);
            Patrol patrol = system.SpawnPatrol(def, count, at, rotation, velocity, routeSpeed: 0f);
            patrol.Team = new Team(nextTeam + side);
            foreach (AiShip ai in patrol.Ships)
            {
                ulong shipSeed = seed ^ unchecked((ulong)(side * 4 + ai.Slot + 1) * 0xD1B54A32D192ED03UL);
                ai.Board.Random = new AiRandom(shipSeed);
                AiSettings settings = side == 0 && firstSettings is not null ? firstSettings
                    : side == 1 && teams.Chase ? AiSettings.Pursuer
                    : AiSettings.Default;
                ai.Settings = personality ? settings.WithPersonality(AiSettings.PersonalityStream(shipSeed)) : settings;
            }
            sides[side] = patrol;
        }
        system.SetHostile(sides[0].Team, sides[1].Team);
        foreach (Patrol side in sides)
        {
            foreach (AiShip ai in side.Ships)
            {
                system.KeepHostile(ai);
            }
        }
        return new ArenaFight
        {
            Teams = teams,
            Seed = seed,
            Sides = sides
        };
    }
}
