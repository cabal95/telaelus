using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Godot;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Bots.Space;

/// <summary>What one bench runs.</summary>
public sealed record AiBenchOptions
{
    public int Ships { get; init; } = 30;
    public float Seconds { get; init; } = 120f;
    public int Seed { get; init; } = 1;
    public bool Armed { get; init; }
}

/// <summary>One layer's microseconds per sim tick.</summary>
public sealed record LayerResult(string Layer, double AverageMicros, double P99Micros, double MaxMicros);

/// <summary>A bench's numbers, as its JSON file holds them.</summary>
public sealed record AiBenchResult
{
    public required int Ships { get; init; }
    public required float Seconds { get; init; }
    public required int Seed { get; init; }
    public required bool Armed { get; init; }
    public required int SimTicks { get; init; }

    /// <summary>Senses, tree, pilot, rays, then the total, each per sim tick.</summary>
    public required List<LayerResult> Layers { get; init; }

    public required long TreeTicks { get; init; }
    public required double NodesPerTreeTick { get; init; }
    public required int MaxNodes { get; init; }

    public LayerResult Total => Layers.Single(l => l.Layer == "total");
}

/// <summary>
/// The AI benchmark, engine-free and repeatable: wakes patrols of three around a weaving Scout in
/// open space, provokes one patrol as a ram would (armed, a dogfight; unarmed, a flight), and steps
/// the system with timing on, measuring each layer per sim tick and the trees' node visits. See
/// "Timing" in docs/blueprints/space.md.
/// </summary>
public static class AiBench
{
    /// <summary>The working budget: the whole AI, per sim tick, on average (µs).</summary>
    public const double BudgetMicros = 500.0;

    /// <summary>A layer this much slower on average than the baseline is flagged ...</summary>
    public const double SlowerShare = 0.2;

    /// <summary>... when it is also this many microseconds slower (tiny layers jitter by more than a fifth).</summary>
    public const double SlowerFloorMicros = 1.0;

    private const float Tick = 1f / 30f;
    private const float WarmUpSeconds = 2f;

    public static AiBenchResult Run(AiBenchOptions options)
    {
        using var system = new StarSystem(options.Seed);
        PlanetBody planet = system.Layout.DefaultStartPlanet!;
        system.PlaceShipAtLaunch(ShipDef.Scout, planet);
        SpacePos open = SystemGenerator.LaunchPointOver(planet) + new Vector3(0f, 60_000f, 0f);
        system.MoveShip(open, Quaternion.Identity, Vector3.Forward * 250f);

        ShipDef def = ShipDef.Patrol with
        {
            Armed = options.Armed
        };
        var random = new AiRandom((ulong)options.Seed * 0x9E3779B97F4A7C15UL + 1);
        var patrols = new List<Patrol>();
        for (int left = options.Ships; left > 0; left -= 3)
        {
            Vector3 heading = random.NextDirection();
            Vector3 place = random.NextDirection() * (1_500f + 2_000f * random.NextFloat());
            Quaternion facing = CruiseDrive.LookRotation(heading, FightGeometry.Square(heading, Vector3.Up));
            patrols.Add(system.SpawnPatrol(def, Math.Min(3, left), open + place, facing, heading * 200f));
        }
        system.Provoke(patrols[0].Ships[0], Blackboard.PlayerTarget);

        int layers = Enum.GetValues<AiLayer>().Length;
        var perTick = new List<double>[layers + 1];
        for (int i = 0; i <= layers; i++)
        {
            perTick[i] = new List<double>();
        }
        int warmUp = (int)MathF.Round(WarmUpSeconds / Tick);
        int ticks = (int)MathF.Round(options.Seconds / Tick);
        float sweep = ShipDef.Scout.TopSpeed / ShipDef.Scout.ThrottleSweepSeconds;
        for (int tick = 0; tick < warmUp + ticks; tick++)
        {
            if (tick == warmUp)
            {
                system.AiStats.ResetTotals();
                system.AiStats.Timing = true;
            }
            float t = tick * Tick;
            Ship player = system.Ship!;
            system.Intent = new ShipIntent
            {
                ThrottleChange = Math.Clamp((250f - player.Throttle) / (sweep * Tick), -1f, 1f),
                Turn = new Vector3(0.5f * MathF.Sin(t * 0.7f), 0.6f * MathF.Cos(t * 0.45f), 0f)
            };
            system.Step(Tick);
            if (tick < warmUp)
            {
                continue;
            }
            double total = 0;
            for (int i = 0; i < layers; i++)
            {
                double micros = system.AiStats.LastTickMicros[i];
                perTick[i].Add(micros);
                total += micros;
            }
            perTick[layers].Add(total);
        }

        var results = new List<LayerResult>();
        for (int i = 0; i <= layers; i++)
        {
            string name = i < layers ? ((AiLayer)i).ToString().ToLowerInvariant() : "total";
            List<double> sorted = perTick[i].OrderBy(m => m).ToList();
            results.Add(new LayerResult(name, sorted.Average(), Percentile(sorted, 0.99), sorted[^1]));
        }
        TreeWindow tree = system.AiStats.Totals.Single();
        return new AiBenchResult
        {
            Ships = options.Ships,
            Seconds = options.Seconds,
            Seed = options.Seed,
            Armed = options.Armed,
            SimTicks = ticks,
            Layers = results,
            TreeTicks = tree.Ticks,
            NodesPerTreeTick = tree.NodesPerTick,
            MaxNodes = tree.MaxNodes
        };
    }

    private static double Percentile(List<double> sorted, double share)
    {
        int index = Math.Clamp((int)Math.Ceiling(share * sorted.Count) - 1, 0, sorted.Count - 1);
        return sorted[index];
    }

    /// <summary>The layers whose average is more than <see cref="SlowerShare"/> (and <see cref="SlowerFloorMicros"/>) worse than the baseline's.</summary>
    public static List<string> Slower(AiBenchResult run, AiBenchResult baseline)
    {
        var slower = new List<string>();
        foreach (LayerResult layer in run.Layers)
        {
            LayerResult? before = baseline.Layers.FirstOrDefault(l => l.Layer == layer.Layer);
            if (before is null)
            {
                continue;
            }
            double worse = layer.AverageMicros - before.AverageMicros;
            if (worse > SlowerFloorMicros && worse > before.AverageMicros * SlowerShare)
            {
                slower.Add(layer.Layer);
            }
        }
        return slower;
    }

    /// <summary>The bench as a table, with the change from a baseline beside each average when one is given.</summary>
    public static string Report(AiBenchResult run, AiBenchResult? baseline)
    {
        var text = new StringBuilder();
        text.AppendLine($"ai-bench: {run.Ships} ships, {run.Seconds:0.#} s, seed {run.Seed}, {(run.Armed ? "armed" : "unarmed")}");
        text.AppendLine("layer     avg µs   p99 µs   max µs" + (baseline is null ? "" : "   avg vs baseline"));
        List<string> slower = baseline is null ? new List<string>() : Slower(run, baseline);
        foreach (LayerResult layer in run.Layers)
        {
            text.Append($"{layer.Layer,-8}{layer.AverageMicros,8:F1}{layer.P99Micros,9:F1}{layer.MaxMicros,9:F1}");
            if (baseline?.Layers.FirstOrDefault(l => l.Layer == layer.Layer) is LayerResult before)
            {
                double change = before.AverageMicros > 0 ? (layer.AverageMicros / before.AverageMicros - 1.0) * 100.0 : 0.0;
                text.Append($"   {change,+6:+0;-0;0}%");
                if (slower.Contains(layer.Layer))
                {
                    text.Append("  SLOWER");
                }
            }
            text.AppendLine();
        }
        text.AppendLine($"nodes per tree tick {run.NodesPerTreeTick:F1} (most {run.MaxNodes}), {run.TreeTicks} tree ticks");
        text.AppendLine(run.Total.AverageMicros <= BudgetMicros
            ? $"within the budget of {BudgetMicros:0} µs a sim tick"
            : $"OVER the budget of {BudgetMicros:0} µs a sim tick");
        return text.ToString();
    }

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true
    };

    public static void Write(AiBenchResult run, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(run, Json));
    }

    public static AiBenchResult Read(string path)
    {
        return JsonSerializer.Deserialize<AiBenchResult>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException($"No bench in {path}");
    }
}
