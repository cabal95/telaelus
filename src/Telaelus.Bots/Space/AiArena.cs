using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Godot;
using Telaelus.Imaging;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Bots.Space;

/// <summary>What <c>ai-arena</c> runs: the teams, how many fights, the seed, the first team's settings, and whether to draw trails.</summary>
public sealed record ArenaOptions
{
    public ArenaTeams Teams { get; init; } = new(2, 2);

    public int Fights { get; init; } = 200;

    public int Seed { get; init; } = 1;

    /// <summary>Settings changed for the first team only, by name (<see cref="AiSettings.All"/>).</summary>
    public IReadOnlyList<(string Name, double Value)> Settings { get; init; } = Array.Empty<(string, double)>();

    public bool Trails { get; init; }

    /// <summary>Every ship on the plain settings, no personality drawn (<c>--plain</c>).</summary>
    public bool Plain { get; init; }

    /// <summary>A fight with both teams left after this long ends undecided (s).</summary>
    public double MaxSeconds { get; init; } = 300;

    /// <summary>The first team's settings: the defaults with <see cref="Settings"/> applied.</summary>
    public AiSettings FirstSettings()
    {
        AiSettings settings = AiSettings.Default;
        foreach ((string name, double value) in Settings)
        {
            settings = settings.With(name, value);
        }
        return settings;
    }

    /// <summary>"aimError=0, combatSpeed=100", or "" for none.</summary>
    public string SettingsText() => string.Join(", ", Settings.Select(s => $"{s.Name}={s.Value.ToString(CultureInfo.InvariantCulture)}"));
}

/// <summary>One side's counts in one fight (or summed over many).</summary>
public sealed class SideCounts
{
    public int Ships { get; set; }

    /// <summary>Ship-seconds alive and awake.</summary>
    public double ShipSeconds { get; set; }

    /// <summary>Ticks at or above the combat speed with the nose more than 90° off the velocity.</summary>
    public int Flips { get; set; }

    /// <summary>Times a ship's tree branch changed.</summary>
    public int BranchChanges { get; set; }

    public double DefensiveSeconds { get; set; }

    public double OffensiveSeconds { get; set; }

    public double NeutralSeconds { get; set; }

    /// <summary>Time spent Turning (a turning fight it was breaking).</summary>
    public double TurningSeconds { get; set; }

    /// <summary>Shots fired, by the shooter's situation (Neutral, Defensive, Offensive, Turning).</summary>
    public int[] Shots { get; set; } = new int[4];

    /// <summary>Hits landed, by the shooter's situation at the hit.</summary>
    public int[] Hits { get; set; } = new int[4];

    /// <summary>Shots fired from behind (within 90° of its tail) at a target that was evading, and hits on one.</summary>
    public int ShotsAtEvading { get; set; }

    public int HitsOnEvading { get; set; }

    /// <summary>Shots from behind at, and hits on, a target that was not.</summary>
    public int ShotsAtSteady { get; set; }

    public int HitsOnSteady { get; set; }

    /// <summary>
    /// Time this side's ships were on an enemy's tail: within <see cref="AiArena.TailDistance"/>
    /// behind their target with the nose within <see cref="AiArena.TailNose"/> of the lead.
    /// </summary>
    public double OnTailSeconds { get; set; }

    /// <summary>Bolt hits this side took.</summary>
    public int HitsTaken { get; set; }

    /// <summary>Its ships destroyed.</summary>
    public int Destroyed { get; set; }

    public int RockCollisions { get; set; }

    public int ShipCollisions { get; set; }

    /// <summary>The slowest a ship flew in a Fight branch, past the first seconds and not within them after Turning or a collision; null if none fought.</summary>
    public double? LowestCombatSpeed { get; set; }

    public void Add(SideCounts other)
    {
        Ships += other.Ships;
        ShipSeconds += other.ShipSeconds;
        Flips += other.Flips;
        BranchChanges += other.BranchChanges;
        DefensiveSeconds += other.DefensiveSeconds;
        OffensiveSeconds += other.OffensiveSeconds;
        NeutralSeconds += other.NeutralSeconds;
        TurningSeconds += other.TurningSeconds;
        for (int i = 0; i < Math.Min(4, Math.Min(Shots.Length, other.Shots.Length)); i++)
        {
            Shots[i] += other.Shots[i];
            Hits[i] += other.Hits[i];
        }
        ShotsAtEvading += other.ShotsAtEvading;
        HitsOnEvading += other.HitsOnEvading;
        ShotsAtSteady += other.ShotsAtSteady;
        HitsOnSteady += other.HitsOnSteady;
        HitsTaken += other.HitsTaken;
        OnTailSeconds += other.OnTailSeconds;
        Destroyed += other.Destroyed;
        RockCollisions += other.RockCollisions;
        ShipCollisions += other.ShipCollisions;
        if (other.LowestCombatSpeed is double low)
        {
            LowestCombatSpeed = LowestCombatSpeed is double mine ? Math.Min(mine, low) : low;
        }
    }
}

/// <summary>One fight's outcome: a line of <c>fights.jsonl</c>.</summary>
public sealed record FightResult
{
    public required int Fight { get; init; }

    public required string Seed { get; init; }

    public required string Teams { get; init; }

    /// <summary>The side that won (0 the first, 1 the second), or null when the time ran out.</summary>
    public required int? Winner { get; init; }

    public required double Seconds { get; init; }

    /// <summary>Whether 60 s passed with no hits while both sides fought.</summary>
    public required bool Stalemate { get; init; }

    public required SideCounts[] Sides { get; init; }
}

/// <summary>A measure of the summary: its value for each side and overall, the range it should be in, and how far it may move from a baseline.</summary>
public sealed record ArenaMeasure
{
    public required string Name { get; init; }

    public double? First { get; init; }

    public double? Second { get; init; }

    public double? All { get; init; }

    /// <summary>What a correct value looks like, in words.</summary>
    public required string Correct { get; init; }

    /// <summary>Whether the value is correct; null where the measure has no fixed range (or no value).</summary>
    public bool? Held { get; init; }

    /// <summary>How far the value may move from a baseline before it is flagged (absolute).</summary>
    public required double Tolerance { get; init; }
}

/// <summary>An arena run's summary (<c>summary.json</c>).</summary>
public sealed record ArenaSummary
{
    public required string Teams { get; init; }

    public required int Fights { get; init; }

    public required int Seed { get; init; }

    public required string Settings { get; init; }

    public required IReadOnlyList<ArenaMeasure> Measures { get; init; }
}

/// <summary>A direction check: a setting on the first team and the measure it should move, with which way.</summary>
public sealed record ArenaCheck(string Setting, double Value, string Measure, int Sign, string Why)
{
    /// <summary>The standard list <c>--checks</c> runs.</summary>
    public static readonly IReadOnlyList<ArenaCheck> Standard = new ArenaCheck[]
    {
        new("aimError", 0, "Win share", +1, "with no aim error the first team wins more"),
        new("commitSeconds", 0, "Branch changes per ship-second", +1, "with no commitment its branch changes rise"),
        new("fireCone", 0.5, "Shots per ship-minute", -1, "with a narrow cone it fires less"),
        new("turnEffort", 1, "Win share", +1, "turning at its full rate, it wins more"),
        new("hardBreakSeconds", 0, "Hits taken per ship-minute", +1, "never breaking hard, it is hit more"),
        new("gunRange", 400, "Shots per ship-minute", -1, "holding fire past 400 m, it fires less")
    };

    /// <summary>The list <c>--checks</c> runs for <c>--teams chase</c> (the setting on the Patrol).</summary>
    public static readonly IReadOnlyList<ArenaCheck> Chase = new ArenaCheck[]
    {
        new("turnEffort", 1, "Pursuer on the tail share", -1, "turning at its full rate, the Patrol is harder to stay behind"),
        new("extendSeconds", 0, "Pursuer on the tail share", -1, "never extending, it gives the pursuer no straight stretch"),
        new("hardBreakSeconds", 0, "Hits taken per ship-minute", +1, "never breaking hard, it is hit more")
    };
}

/// <summary>
/// The AI arena (bots.md, "AI arena"): many seeded fights between two teams of armed ships,
/// engine-free, measured for the signs of a wrong fight (unfair wins, flips, dithering, endless
/// circling), with summaries, baseline comparison, direction checks, and trails.
/// </summary>
public static class AiArena
{
    private const float Tick = 1f / 30f;

    /// <summary>A fight is a stalemate after this long with no hits while both sides fight (s).</summary>
    public const double StalemateSeconds = 60;

    /// <summary>The lowest combat speed is read only after this long into a fight, past the start at the combat speed (s).</summary>
    private const double SpeedGraceSeconds = 5;

    /// <summary>A chase's pursuer should kill the Patrol within this long in most fights (s).</summary>
    public const double ChaseKillSeconds = 60;

    /// <summary>On a ship's tail: within this distance behind it (m) with the nose within <see cref="TailNose"/> of the lead (degrees).</summary>
    public const float TailDistance = 1_000f;

    public const float TailNose = 5f;

    /// <summary>Trail samples are this many ticks apart.</summary>
    private const int TrailTicks = 6;

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly JsonSerializerOptions JsonIndented = new(Json)
    {
        WriteIndented = true
    };

    /// <summary>Runs every fight (in parallel; each is its own system, so the results are the same either way), in fight order.</summary>
    public static List<FightResult> Run(ArenaOptions options, string? trailsDir = null)
    {
        AiSettings first = options.FirstSettings();
        var results = new FightResult[options.Fights];
        Parallel.For(0, options.Fights, fight =>
        {
            results[fight] = Fight(options, first, fight + 1, trailsDir);
        });
        return results.ToList();
    }

    /// <summary>The lowest speed a correct fight keeps to outside Turning (m/s): the combat speed less a little for a ship still regaining it.</summary>
    private const float LowestSpeed = AiPilot.CombatSpeed - 10f;

    /// <summary>Whether a shooter is behind its target (within 90° of its tail): the shots that tell whether evading works, head-on passes left out.</summary>
    private static bool FromBehind(AiShip shooter, AiShip target)
    {
        if (shooter.Ship is not Ship from || target.Ship is not Ship at)
        {
            return false;
        }
        return FightGeometry.Measure(from.Position, from.Forward, at.Position, at.Forward).OffItsTail < 90f;
    }

    /// <summary>One fight in a fresh system of its seed, stepped until one side is gone or the time runs out.</summary>
    public static FightResult Fight(ArenaOptions options, AiSettings firstSettings, int number, string? trailsDir = null)
    {
        ulong seed = Arena.FightSeed(options.Seed, number);
        using var system = new StarSystem((int)(seed & 0x7FFFFFFF));
        SpacePos center = Arena.FieldSpot(system);
        AsteroidField field = system.Layout.Fields[0];
        Vector3 up = field.Rotation * Vector3.Up;
        system.PlaceShipAtLaunch(ShipDef.Scout, system.Layout.DefaultStartPlanet!);
        system.MoveShip(center + up * Arena.ParkDistance, Quaternion.Identity, Vector3.Zero);
        ArenaFight fight = Arena.Place(system, options.Teams, center, seed, firstSettings, personality: !options.Plain);

        var side = new Dictionary<int, int>();
        var counts = new[] { new SideCounts(), new SideCounts() };
        for (int s = 0; s < 2; s++)
        {
            foreach (AiShip ai in fight.Sides[s].Ships)
            {
                side[ai.Id] = s;
            }
            counts[s].Ships = fight.Sides[s].Ships.Count;
        }
        List<AiShip> ships = fight.Ships.ToList();
        var branches = ships.ToDictionary(ai => ai.Id, ai => ai.Board.Branch);
        var lastTurning = new Dictionary<int, double>();
        var lastBump = new Dictionary<int, double>();
        var collisions = new Dictionary<int, int>();
        var trail = trailsDir is null ? null : new Trail(ships, side);
        long seenEffect = system.Effects.Count > 0 ? system.Effects[^1].Seq : 0;
        double lastHit = 0;
        bool stalemate = false;
        int maxTicks = (int)Math.Round(options.MaxSeconds / Tick);
        int ticks = 0;
        int? winner = null;
        for (; ticks < maxTicks && winner is null; ticks++)
        {
            system.Step(Tick);
            double now = (ticks + 1) * Tick;
            foreach (AiShip ai in ships)
            {
                if (ai.Ship is not Ship ship)
                {
                    continue;
                }
                SideCounts c = counts[side[ai.Id]];
                c.ShipSeconds += Tick;
                switch (ai.Board.Situation)
                {
                    case Situation.Defensive:
                        c.DefensiveSeconds += Tick;
                        break;
                    case Situation.Offensive:
                        c.OffensiveSeconds += Tick;
                        break;
                    case Situation.Turning:
                        c.TurningSeconds += Tick;
                        lastTurning[ai.Id] = now;
                        break;
                    default:
                        c.NeutralSeconds += Tick;
                        break;
                }
                if (ai.Def.Armed && AiSenses.Target(ai) is Ship aimed && Ai(system, ai.Board.Target) is AiShip enemy && FromBehind(ai, enemy)
                    && SpacePos.Distance(ship.Position, aimed.Position) < TailDistance
                    && Mathf.RadToDeg(ship.Forward.AngleTo(AiGunner.LeadDirection(ai, ship, aimed))) < TailNose)
                {
                    c.OnTailSeconds += Tick;
                }
                float speed = ship.Velocity.Length();
                if (ai.Board.Branch != branches[ai.Id])
                {
                    c.BranchChanges++;
                    branches[ai.Id] = ai.Board.Branch;
                }
                int bumps = ai.RockCollisions + ai.ShipCollisions;
                if (bumps != collisions.GetValueOrDefault(ai.Id))
                {
                    collisions[ai.Id] = bumps;
                    lastBump[ai.Id] = now;
                }
                bool settled = now - lastBump.GetValueOrDefault(ai.Id, double.MinValue) > SpeedGraceSeconds;
                // A bounce off a rock turns the velocity under the nose; that is not a flip.
                if (settled && speed >= AiPilot.CombatSpeed && ship.Forward.AngleTo(ship.Velocity) > Mathf.Pi / 2f)
                {
                    c.Flips++;
                }
                // Past the first seconds, and not just after tightening a turning fight or a crash.
                if (now > SpeedGraceSeconds && now - lastTurning.GetValueOrDefault(ai.Id, double.MinValue) > SpeedGraceSeconds
                    && settled
                    && ai.Board.Branch.StartsWith("Grudge/Respond/Fight", StringComparison.Ordinal))
                {
                    c.LowestCombatSpeed = Math.Min(c.LowestCombatSpeed ?? double.MaxValue, speed);
                }
            }
            foreach (SpaceEffect effect in system.Effects)
            {
                if (effect.Seq <= seenEffect)
                {
                    continue;
                }
                seenEffect = effect.Seq;
                AiShip? shooter = Ai(system, effect.Owner);
                if (shooter is null || !side.TryGetValue(shooter.Id, out int s))
                {
                    continue;
                }
                SideCounts c = counts[s];
                int situation = (int)shooter.Board.Situation;
                if (effect.Kind == SpaceEffectKind.Shot)
                {
                    c.Shots[situation]++;
                    if (Ai(system, shooter.Board.Target) is AiShip aimedAt && FromBehind(shooter, aimedAt))
                    {
                        if (aimedAt.Board.Goal == GoalKind.Evade)
                        {
                            c.ShotsAtEvading++;
                        }
                        else
                        {
                            c.ShotsAtSteady++;
                        }
                    }
                }
                else if (effect.Kind == SpaceEffectKind.Hit && Ai(system, effect.Struck) is AiShip struck && side.TryGetValue(struck.Id, out int other))
                {
                    c.Hits[situation]++;
                    if (FromBehind(shooter, struck))
                    {
                        if (struck.Board.Goal == GoalKind.Evade)
                        {
                            c.HitsOnEvading++;
                        }
                        else
                        {
                            c.HitsOnSteady++;
                        }
                    }
                    counts[other].HitsTaken++;
                    lastHit = now;
                    trail?.Hit(effect.Position);
                }
            }
            if (now - lastHit >= StalemateSeconds)
            {
                stalemate = true;
            }
            if (trail is not null && ticks % TrailTicks == 0)
            {
                trail.Sample(ships);
            }
            winner = fight.Winner;
        }
        foreach (AiShip ai in ships)
        {
            SideCounts c = counts[side[ai.Id]];
            c.Destroyed += ai.Destroyed ? 1 : 0;
            c.RockCollisions += ai.RockCollisions;
            c.ShipCollisions += ai.ShipCollisions;
        }
        var result = new FightResult
        {
            Fight = number,
            Seed = seed.ToString("x16", CultureInfo.InvariantCulture),
            Teams = options.Teams.ToString(),
            Winner = winner,
            Seconds = Math.Round(ticks * Tick, 3),
            Stalemate = stalemate,
            Sides = counts
        };
        if (trail is not null && trailsDir is not null)
        {
            trail.Sample(ships);
            trail.Draw(system, field, center, result).Save(Path.Combine(trailsDir, $"{number:000}.png"));
        }
        return result;
    }

    private static AiShip? Ai(StarSystem system, int target)
    {
        int id = target - 1;
        return id >= 0 && id < system.AiShips.Count ? system.AiShips[id] : null;
    }

    // ---- The summary ---------------------------------------------------------

    /// <summary>The measures over every fight, with the "Correct" ranges and their tolerances (first guesses, set from the first runs).</summary>
    public static ArenaSummary Summarize(ArenaOptions options, IReadOnlyList<FightResult> fights)
    {
        var first = new SideCounts();
        var second = new SideCounts();
        foreach (FightResult fight in fights)
        {
            first.Add(fight.Sides[0]);
            second.Add(fight.Sides[1]);
        }
        var all = new SideCounts();
        all.Add(first);
        all.Add(second);
        int n = fights.Count;
        bool identical = !options.Teams.Scout && !options.Teams.Chase && options.Teams.First == options.Teams.Second && options.Settings.Count == 0;
        double winFirst = n == 0 ? 0 : fights.Count(f => f.Winner == 0) / (double)n;
        double winSecond = n == 0 ? 0 : fights.Count(f => f.Winner == 1) / (double)n;
        List<double> kills = fights.Where(f => f.Winner is not null).Select(f => f.Seconds).OrderBy(s => s).ToList();
        double stalemates = n == 0 ? 0 : fights.Count(f => f.Stalemate) / (double)n;
        double? Rate(int hits, int shots) => shots == 0 ? null : hits / (double)shots;
        double? PerSecond(double count, double seconds) => seconds <= 0 ? null : count / seconds;
        double? Share(double part, SideCounts c)
        {
            double total = c.DefensiveSeconds + c.OffensiveSeconds + c.NeutralSeconds + c.TurningSeconds;
            return total <= 0 ? null : part / total;
        }
        double? offensiveRate = Rate(all.Hits[2], all.Shots[2]);
        double? neutralRate = Rate(all.Hits[0], all.Shots[0]);
        double? evadingRate = Rate(all.HitsOnEvading, all.ShotsAtEvading);
        double? steadyRate = Rate(all.HitsOnSteady, all.ShotsAtSteady);
        var measures = new List<ArenaMeasure>
        {
            new()
            {
                Name = "Win share",
                First = winFirst,
                Second = winSecond,
                All = n == 0 ? null : fights.Count(f => f.Winner is not null) / (double)n,
                Correct = identical ? "40% to 60% each, between identical teams" : "(teams differ: no fixed range)",
                Held = identical && n > 0 ? winFirst is >= 0.4 and <= 0.6 && winSecond is >= 0.4 and <= 0.6 : null,
                Tolerance = 0.1
            },
            new()
            {
                Name = "Flips",
                First = first.Flips,
                Second = second.Flips,
                All = all.Flips,
                Correct = "0",
                Held = all.Flips == 0,
                Tolerance = 0
            },
            new()
            {
                Name = "Branch changes per ship-second",
                First = PerSecond(first.BranchChanges, first.ShipSeconds),
                Second = PerSecond(second.BranchChanges, second.ShipSeconds),
                All = PerSecond(all.BranchChanges, all.ShipSeconds),
                Correct = "under 1",
                Held = PerSecond(all.BranchChanges, all.ShipSeconds) is double b ? b < 1 : null,
                Tolerance = 0.1
            },
            new()
            {
                Name = "Neutral share",
                First = Share(first.NeutralSeconds, first),
                Second = Share(second.NeutralSeconds, second),
                All = Share(all.NeutralSeconds, all),
                Correct = "under 50%",
                Held = Share(all.NeutralSeconds, all) is double s ? s < 0.5 : null,
                Tolerance = 0.1
            },
            new()
            {
                Name = "Defensive share",
                First = Share(first.DefensiveSeconds, first),
                Second = Share(second.DefensiveSeconds, second),
                All = Share(all.DefensiveSeconds, all),
                Correct = "",
                Held = null,
                Tolerance = 0.1
            },
            new()
            {
                Name = "Offensive share",
                First = Share(first.OffensiveSeconds, first),
                Second = Share(second.OffensiveSeconds, second),
                All = Share(all.OffensiveSeconds, all),
                Correct = "",
                Held = null,
                Tolerance = 0.1
            },
            new()
            {
                Name = "Turning share",
                First = Share(first.TurningSeconds, first),
                Second = Share(second.TurningSeconds, second),
                All = Share(all.TurningSeconds, all),
                Correct = "",
                Held = null,
                Tolerance = 0.1
            },
            new()
            {
                Name = "Hit rate",
                First = Rate(first.Hits.Sum(), first.Shots.Sum()),
                Second = Rate(second.Hits.Sum(), second.Shots.Sum()),
                All = Rate(all.Hits.Sum(), all.Shots.Sum()),
                Correct = "",
                Held = null,
                Tolerance = 0.05
            },
            new()
            {
                Name = "Hit rate, shooter Offensive",
                All = offensiveRate,
                // Reported only: with a lead that bends with the target's turn, a head-on pass from
                // neutral hits as often as a shot from behind (Dogfight).
                Correct = "",
                Held = null,
                Tolerance = 0.05
            },
            new()
            {
                Name = "Hit rate, shooter Neutral",
                All = neutralRate,
                Correct = "",
                Held = null,
                Tolerance = 0.05
            },
            new()
            {
                Name = "Hit rate, shooter Defensive",
                All = Rate(all.Hits[1], all.Shots[1]),
                Correct = "",
                Held = null,
                Tolerance = 0.05
            },
            new()
            {
                Name = "Hit rate, shooter Turning",
                All = Rate(all.Hits[3], all.Shots[3]),
                Correct = "",
                Held = null,
                Tolerance = 0.05
            },
            new()
            {
                Name = "Hit rate on an evading target",
                All = evadingRate,
                // Reported only: a ship attacked from behind is nearly always evading, and the ones that
                // are not are mostly a wingmate's other fight, so the two rates are not alike; the
                // jink check asks whether evading helps.
                Correct = "",
                Held = null,
                Tolerance = 0.05
            },
            new()
            {
                Name = "Hit rate on a steady target",
                All = steadyRate,
                Correct = "",
                Held = null,
                Tolerance = 0.05
            },
            new()
            {
                Name = "Shots per ship-minute",
                First = PerSecond(first.Shots.Sum() * 60.0, first.ShipSeconds),
                Second = PerSecond(second.Shots.Sum() * 60.0, second.ShipSeconds),
                All = PerSecond(all.Shots.Sum() * 60.0, all.ShipSeconds),
                Correct = "",
                Held = null,
                Tolerance = 10
            },
            new()
            {
                Name = "Hits taken per ship-minute",
                First = PerSecond(first.HitsTaken * 60.0, first.ShipSeconds),
                Second = PerSecond(second.HitsTaken * 60.0, second.ShipSeconds),
                All = PerSecond(all.HitsTaken * 60.0, all.ShipSeconds),
                Correct = "",
                Held = null,
                Tolerance = 2
            },
            new()
            {
                Name = "Time to kill, median (s)",
                All = kills.Count == 0 ? null : kills[kills.Count / 2],
                Correct = "",
                Held = null,
                Tolerance = 15
            },
            new()
            {
                Name = "Time to kill, longest (s)",
                All = kills.Count == 0 ? null : kills[^1],
                Correct = $"within the {options.MaxSeconds:0} s limit in 99% of fights",
                Held = n == 0 ? null : fights.Count(f => f.Winner is not null) >= 0.99 * n,
                Tolerance = 60
            },
            new()
            {
                Name = "Stalemate share",
                All = stalemates,
                Correct = "under 5%",
                Held = stalemates < 0.05,
                Tolerance = 0.05
            },
            new()
            {
                Name = "Rock collisions per fight",
                All = n == 0 ? null : all.RockCollisions / (double)n,
                Correct = "rare: under 0.5",
                Held = n == 0 ? null : all.RockCollisions / (double)n < 0.5,
                Tolerance = 0.25
            },
            new()
            {
                Name = "Ship collisions per fight",
                All = n == 0 ? null : all.ShipCollisions / (double)n,
                Correct = "rare: under 0.5",
                Held = n == 0 ? null : all.ShipCollisions / (double)n < 0.5,
                Tolerance = 0.25
            },
            new()
            {
                Name = "On the tail share",
                First = first.ShipSeconds <= 0 ? null : first.OnTailSeconds / first.ShipSeconds,
                Second = second.ShipSeconds <= 0 ? null : second.OnTailSeconds / second.ShipSeconds,
                All = all.ShipSeconds <= 0 ? null : all.OnTailSeconds / all.ShipSeconds,
                Correct = "",
                Held = null,
                Tolerance = 0.05
            },
            new()
            {
                Name = "Lowest combat speed (m/s)",
                First = first.LowestCombatSpeed,
                Second = second.LowestCombatSpeed,
                All = all.LowestCombatSpeed,
                Correct = $"at or above {LowestSpeed:0}",
                Held = all.LowestCombatSpeed is double low ? low >= LowestSpeed : null,
                Tolerance = 20
            }
        };
        if (options.Teams.Chase)
        {
            // The chase: how well a player's stand-in (the second side, a Scout) stays behind a
            // Patrol and kills it.
            double? onTail = second.ShipSeconds <= 0 ? null : second.OnTailSeconds / second.ShipSeconds;
            double quick = n == 0 ? 0 : fights.Count(f => f.Winner == 1 && f.Seconds <= ChaseKillSeconds) / (double)n;
            List<double> chaseKills = fights.Where(f => f.Winner == 1).Select(f => f.Seconds).OrderBy(s => s).ToList();
            measures.Add(new ArenaMeasure
            {
                Name = "Pursuer on the tail share",
                All = onTail,
                Correct = "at least 30%",
                Held = onTail is double t ? t >= 0.3 : null,
                Tolerance = 0.05
            });
            measures.Add(new ArenaMeasure
            {
                Name = "Pursuer kills within 60 s",
                All = quick,
                Correct = "most fights: over 50%",
                Held = n == 0 ? null : quick > 0.5,
                Tolerance = 0.1
            });
            measures.Add(new ArenaMeasure
            {
                Name = "Pursuer's time to kill, median (s)",
                All = chaseKills.Count == 0 ? null : chaseKills[chaseKills.Count / 2],
                Correct = "",
                Held = null,
                Tolerance = 15
            });
        }
        return new ArenaSummary
        {
            Teams = options.Teams.ToString(),
            Fights = n,
            Seed = options.Seed,
            Settings = options.SettingsText(),
            Measures = measures
        };
    }

    /// <summary>A measure's value by name: the first side's where it has one, else the overall.</summary>
    public static double? FirstValue(ArenaSummary summary, string measure)
    {
        ArenaMeasure m = summary.Measures.First(x => x.Name == measure);
        return m.First ?? m.All;
    }

    /// <summary>The measures that moved past their tolerance from a baseline (any side, or overall).</summary>
    public static List<string> Moved(ArenaSummary baseline, ArenaSummary run)
    {
        var moved = new List<string>();
        foreach (ArenaMeasure now in run.Measures)
        {
            ArenaMeasure? before = baseline.Measures.FirstOrDefault(m => m.Name == now.Name);
            if (before is null)
            {
                continue;
            }
            bool Past(double? a, double? b) => a is double x && b is double y && Math.Abs(x - y) > now.Tolerance + 1e-9;
            if (Past(before.First, now.First) || Past(before.Second, now.Second) || Past(before.All, now.All))
            {
                moved.Add(now.Name);
            }
        }
        return moved;
    }

    public static string Markdown(ArenaSummary summary, ArenaSummary? baseline = null)
    {
        var text = new StringBuilder();
        text.AppendLine($"# AI arena: {summary.Teams}, {summary.Fights} fights, seed {summary.Seed}");
        text.AppendLine();
        if (summary.Settings.Length > 0)
        {
            text.AppendLine($"First team's settings: {summary.Settings}.");
            text.AppendLine();
        }
        List<string> moved = baseline is null ? new List<string>() : Moved(baseline, summary);
        text.AppendLine(baseline is null
            ? "| Measure | First | Second | All | Correct | Held |"
            : "| Measure | First | Second | All | Baseline (all) | Correct | Held | Moved |");
        text.AppendLine(baseline is null ? "|---|---|---|---|---|---|" : "|---|---|---|---|---|---|---|---|");
        foreach (ArenaMeasure m in summary.Measures)
        {
            string held = m.Held switch
            {
                true => "yes",
                false => "**no**",
                null => ""
            };
            string row = $"| {m.Name} | {Value(m.Name, m.First)} | {Value(m.Name, m.Second)} | {Value(m.Name, m.All)} |";
            if (baseline is not null)
            {
                ArenaMeasure? before = baseline.Measures.FirstOrDefault(b => b.Name == m.Name);
                row += $" {Value(m.Name, before?.All ?? before?.First)} |";
            }
            row += $" {m.Correct} | {held} |";
            if (baseline is not null)
            {
                row += moved.Contains(m.Name) ? " **moved** |" : " |";
            }
            text.AppendLine(row);
        }
        return text.ToString();
    }

    private static string Value(string measure, double? value)
    {
        if (value is not double v)
        {
            return "";
        }
        bool share = measure.Contains("share", StringComparison.OrdinalIgnoreCase) || measure.StartsWith("Hit rate", StringComparison.Ordinal);
        return share ? (v * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%" : v.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static ArenaSummary ReadSummary(string path) => JsonSerializer.Deserialize<ArenaSummary>(File.ReadAllText(path), Json)
        ?? throw new InvalidDataException($"No arena summary in {path}.");

    /// <summary>Writes <c>summary.md</c>, <c>summary.json</c>, and <c>fights.jsonl</c> into a folder.</summary>
    public static void Write(string dir, ArenaSummary summary, IReadOnlyList<FightResult> fights, ArenaSummary? baseline)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "summary.md"), Markdown(summary, baseline));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(summary, JsonIndented));
        File.WriteAllLines(Path.Combine(dir, "fights.jsonl"), fights.Select(f => JsonSerializer.Serialize(f, Json)));
    }

    // ---- Direction checks ----------------------------------------------------

    /// <summary>A direction check's outcome: the measure without the setting and with it, and whether it moved the right way.</summary>
    public sealed record CheckResult(ArenaCheck Check, double? Without, double? With, bool Held);

    /// <summary>Runs the standard checks: the fights once as they are, then once per check with its setting on the first team.</summary>
    public static List<CheckResult> Checks(ArenaOptions options, ArenaSummary without)
    {
        var results = new List<CheckResult>();
        foreach (ArenaCheck check in options.Teams.Chase ? ArenaCheck.Chase : ArenaCheck.Standard)
        {
            ArenaOptions changed = options with
            {
                Settings = new[] { (check.Setting, check.Value) }
            };
            ArenaSummary with = Summarize(changed, Run(changed));
            double? before = FirstValue(without, check.Measure);
            double? after = FirstValue(with, check.Measure);
            bool held = before is double b && after is double a && Math.Sign(a - b) == check.Sign;
            results.Add(new CheckResult(check, before, after, held));
        }
        return results;
    }

    public static string ChecksMarkdown(ArenaOptions options, IReadOnlyList<CheckResult> results)
    {
        var text = new StringBuilder();
        text.AppendLine($"# AI arena checks: {options.Teams}, {options.Fights} fights a run, seed {options.Seed}");
        text.AppendLine();
        text.AppendLine("| Setting on the first team | Measure (first team) | Without | With | Expected | Held |");
        text.AppendLine("|---|---|---|---|---|---|");
        foreach (CheckResult r in results)
        {
            string setting = $"{r.Check.Setting}={r.Check.Value.ToString(CultureInfo.InvariantCulture)}";
            text.AppendLine($"| {setting} | {r.Check.Measure} | {Value(r.Check.Measure, r.Without)} | {Value(r.Check.Measure, r.With)} | {(r.Check.Sign > 0 ? "up" : "down")}: {r.Check.Why} | {(r.Held ? "yes" : "**no**")} |");
        }
        return text.ToString();
    }

    // ---- Trails --------------------------------------------------------------

    /// <summary>A fight's paths, drawn from above (the field's plane) as a PNG.</summary>
    private sealed class Trail
    {
        private const int Size = 800;
        private const int Margin = 40;
        private static readonly (byte, byte, byte) Background = (250, 250, 248);
        private static readonly (byte, byte, byte)[] TeamColors = { (40, 110, 220), (215, 60, 45) };
        private static readonly (byte, byte, byte) RockColor = (175, 175, 175);
        private static readonly (byte, byte, byte) Ink = (40, 40, 40);

        private readonly Dictionary<int, List<SpacePos>> _paths = new();
        private readonly List<SpacePos> _hits = new();
        private readonly Dictionary<int, SpacePos> _lastSeen = new();
        private readonly IReadOnlyDictionary<int, int> _side;

        public Trail(IEnumerable<AiShip> ships, IReadOnlyDictionary<int, int> side)
        {
            _side = side;
            foreach (AiShip ai in ships)
            {
                _paths[ai.Id] = new List<SpacePos>();
            }
        }

        public void Sample(IEnumerable<AiShip> ships)
        {
            foreach (AiShip ai in ships)
            {
                if (ai.Ship is Ship ship)
                {
                    _paths[ai.Id].Add(ship.Position);
                    _lastSeen[ai.Id] = ship.Position;
                }
            }
        }

        public void Hit(SpacePos at) => _hits.Add(at);

        public Png Draw(StarSystem system, AsteroidField field, SpacePos center, FightResult result)
        {
            Vector3 right = field.Rotation * Vector3.Right;
            Vector3 ahead = field.Rotation * Vector3.Forward;
            Vector2 Flat(SpacePos p)
            {
                Vector3 d = p - center;
                return new Vector2(d.Dot(right), d.Dot(ahead));
            }
            var points = _paths.Values.SelectMany(p => p).Select(Flat).ToList();
            float extent = 1_000f;
            foreach (Vector2 p in points)
            {
                extent = Math.Max(extent, Math.Max(Math.Abs(p.X), Math.Abs(p.Y)));
            }
            extent *= 1.05f;
            float scale = (Size / 2f - Margin) / extent;
            (int X, int Y) Pixel(Vector2 p) => ((int)Math.Round(Size / 2f + p.X * scale), (int)Math.Round(Size / 2f - p.Y * scale));

            var png = new Png(Size, Size, Background);
            foreach (Rock rock in system.Rocks)
            {
                Vector2 flat = Flat(rock.Position);
                if (Math.Abs(flat.X) > extent * 1.1f || Math.Abs(flat.Y) > extent * 1.1f)
                {
                    continue;
                }
                float radius = rock.Points.Length == 0 ? 0f : rock.Points.Max(v => v.Length());
                (int x, int y) = Pixel(flat);
                int r = Math.Max(1, (int)Math.Round(radius * scale));
                png.Disc(x, y, r, RockColor, RockColor);
            }
            foreach ((int id, List<SpacePos> path) in _paths)
            {
                (byte, byte, byte) color = TeamColors[_side[id]];
                for (int i = 1; i < path.Count; i++)
                {
                    // Older is fainter: the newest segment full color, the first a quarter.
                    float age = 1f - i / (float)Math.Max(1, path.Count - 1);
                    (byte, byte, byte) shade = Png.Mix(color, Background, age * 0.75f);
                    (int x0, int y0) = Pixel(Flat(path[i - 1]));
                    (int x1, int y1) = Pixel(Flat(path[i]));
                    png.Line(x0, y0, x1, y1, shade);
                    png.Line(x0 + 1, y0, x1 + 1, y1, shade);
                }
                if (path.Count > 0)
                {
                    (int sx, int sy) = Pixel(Flat(path[0]));
                    png.Disc(sx, sy, 4, color, color);
                }
            }
            foreach (SpacePos hit in _hits)
            {
                (int x, int y) = Pixel(Flat(hit));
                png.Disc(x, y, 3, (240, 170, 20), (240, 170, 20));
            }
            foreach ((int id, SpacePos last) in _lastSeen)
            {
                bool destroyed = system.AiShips[id].Destroyed;
                if (destroyed)
                {
                    (int x, int y) = Pixel(Flat(last));
                    png.Cross(x, y, 8, Ink);
                }
            }
            // A scale bar: the largest round length under a quarter of the picture.
            float meters = 100f;
            foreach (float step in new[] { 100f, 200f, 500f, 1_000f, 2_000f, 5_000f, 10_000f })
            {
                if (step * scale <= Size / 4f)
                {
                    meters = step;
                }
            }
            int bar = (int)Math.Round(meters * scale);
            png.Fill(Margin, Size - 24, bar, 3, Ink);
            png.Text(Margin + bar + 8, Size - 30, meters >= 1000 ? $"{meters / 1000:0} KM" : $"{meters:0} M", Ink);
            string outcome = result.Winner switch
            {
                0 => "FIRST WON",
                1 => "SECOND WON",
                _ => "UNDECIDED"
            };
            png.Text(Margin, 14, $"FIGHT {result.Fight}  {result.Teams.ToUpperInvariant()}  {outcome}  {result.Seconds:0} S" + (result.Stalemate ? "  STALEMATE" : ""), Ink);
            return png;
        }
    }
}
