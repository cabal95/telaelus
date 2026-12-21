using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Space;

/// <summary>
/// A planet's station in orbit (space.md, "Stations"): deployed from a Station Core a Cargo
/// Launcher sends up, one per planet, any planet. It sits <see cref="Offset"/> to the side of the
/// planet's launch point and does not move. Its storage is one pool of Cargo by hold weight
/// (<see cref="ResourceDefs.HoldWeight(ResourceType)"/>); its power comes from the core's Solar
/// Cells, and the core always draws part of it. The ship docks at its berth, at the end of a
/// docking arm along -X, nose toward the station.
/// </summary>
public sealed class Station
{
    /// <summary>Where a station sits from its planet's launch point (m): to the side, at the same height.</summary>
    public static readonly Vector3 Offset = new(8_000f, 0f, 0f);

    /// <summary>The Cargo a core's storage holds.</summary>
    public const float Capacity = 100f;

    /// <summary>The Power the core's Solar Cells supply, constant (no day or night in orbit).</summary>
    public const float PowerSupply = 50f;

    /// <summary>The Power the core always draws.</summary>
    public const float CoreDraw = 15f;

    /// <summary>A station's arrival sphere's radius (m): a field's.</summary>
    public const double ArrivalRadius = 25_000;

    /// <summary>The radius of the station's solid drum (m), its body in the physics.</summary>
    public const float BodyRadius = 22f;

    /// <summary>Where the berth is from the station's center (m): the end of the docking arm.</summary>
    public static readonly Vector3 BerthOffset = new(-63f, 0f, 0f);

    /// <summary>A docked ship's rotation: its nose (-Z) toward the station (+X), level.</summary>
    public static readonly Quaternion BerthRotation = new(Vector3.Up, -Mathf.Pi / 2f);

    /// <summary>Where a docking ship first lines up (m from the center), straight out along the arm.</summary>
    public static readonly Vector3 ApproachOffset = new(-200f, 0f, 0f);

    private readonly List<ResourceAmount> _storage = new();

    public Station(int planet, string planetName, SpacePos center, int body)
    {
        Planet = planet;
        Name = planetName + " Station";
        Center = center;
        Body = body;
    }

    /// <summary>The planet's index in its system.</summary>
    public int Planet { get; }

    /// <summary>"Home Station", "III Station".</summary>
    public string Name { get; }

    public SpacePos Center { get; }

    /// <summary>Its body in the physics.</summary>
    public int Body { get; }

    public SpacePos Berth => Center + BerthOffset;

    public SpacePos Approach => Center + ApproachOffset;

    /// <summary>What its storage holds, in the order it arrived.</summary>
    public IReadOnlyList<ResourceAmount> Storage => _storage;

    /// <summary>The Cargo its storage holds, by hold weight.</summary>
    public float Used => ResourceDefs.HoldWeight(_storage);

    /// <summary>The Cargo its storage has free (never below 0).</summary>
    public float Free => MathF.Max(0f, Capacity - Used);

    /// <summary>The Power drawn: the core's, always.</summary>
    public float PowerDrawn => CoreDraw;

    /// <summary>How much of a resource its storage holds.</summary>
    public float Amount(ResourceType type) => _storage.Where(a => a.Type == type).Sum(a => a.Amount);

    /// <summary>Adds amounts to its storage (a launch checked the room first; a load adds what was saved).</summary>
    public void Add(IEnumerable<ResourceAmount> amounts)
    {
        foreach (ResourceAmount amount in amounts)
        {
            if (amount.Amount <= 0f)
            {
                continue;
            }
            int at = _storage.FindIndex(a => a.Type == amount.Type);
            if (at >= 0)
            {
                _storage[at] = _storage[at] with { Amount = _storage[at].Amount + amount.Amount };
            }
            else
            {
                _storage.Add(amount);
            }
        }
    }

    /// <summary>Takes up to an amount of a resource from its storage; returns what was taken.</summary>
    public float Take(ResourceType type, float amount)
    {
        int at = _storage.FindIndex(a => a.Type == type);
        if (at < 0 || amount <= 0f)
        {
            return 0f;
        }
        float taken = MathF.Min(amount, _storage[at].Amount);
        float left = _storage[at].Amount - taken;
        if (left <= 1e-4f)
        {
            _storage.RemoveAt(at);
        }
        else
        {
            _storage[at] = _storage[at] with { Amount = left };
        }
        return taken;
    }

    /// <summary>Whether its storage holds all of some amounts.</summary>
    public bool HasAll(IEnumerable<ResourceAmount> amounts) => amounts.All(a => Amount(a.Type) >= a.Amount - 1e-4f);

    /// <summary>A station's place over a planet: <see cref="Offset"/> from its launch point.</summary>
    public static SpacePos CenterOver(PlanetBody planet) => SystemGenerator.LaunchPointOver(planet) + Offset;
}

/// <summary>Where the ship is with a station's berth.</summary>
public enum DockState
{
    /// <summary>Flying free.</summary>
    None,

    /// <summary>Easing into the berth; no input.</summary>
    Docking,

    /// <summary>At rest in the berth; controls off.</summary>
    Docked,

    /// <summary>Easing back out of the berth; no input.</summary>
    Undocking
}
