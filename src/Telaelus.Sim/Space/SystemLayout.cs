using System.Collections.Generic;
using Godot;

namespace Telaelus.Sim.Space;

/// <summary>What a planet is like. Only some kinds can be landed on.</summary>
public enum PlanetKind
{
    Temperate,
    Barren,
    Ice,
    GasGiant,
    Molten
}

public static class PlanetKinds
{
    /// <summary>Whether a planet of this kind can be landed on.</summary>
    public static bool Landable(PlanetKind kind) => kind is PlanetKind.Temperate or PlanetKind.Barren or PlanetKind.Ice;

    /// <summary>
    /// Whether a player may start on a planet of this kind by default: one whose own ground holds all a
    /// first launch needs. An Ice world has no Crude Oil or Sulfur, so a player could never leave it.
    /// </summary>
    public static bool CanStart(PlanetKind kind) => kind is PlanetKind.Temperate or PlanetKind.Barren;

    /// <summary>The kind's name as the player reads it.</summary>
    public static string Name(PlanetKind kind) => kind switch
    {
        PlanetKind.GasGiant => "Gas giant",
        _ => kind.ToString()
    };

    /// <summary>The radius range of a kind (m).</summary>
    public static (float Min, float Max) Radius(PlanetKind kind) => kind switch
    {
        PlanetKind.GasGiant => (800_000f, 2_000_000f),
        PlanetKind.Molten => (100_000f, 250_000f),
        _ => (120_000f, 300_000f)
    };
}

/// <summary>A planet in a system: where it is, how big, and what kind.</summary>
public sealed record PlanetBody
{
    /// <summary>Its index in <see cref="SystemLayout.PlanetBodies"/>, in orbit order from the star.</summary>
    public required int Index { get; init; }

    public required string Name { get; init; }

    public required PlanetKind Kind { get; init; }

    public required SpacePos Center { get; init; }

    public required float Radius { get; init; }

    public bool Landable => PlanetKinds.Landable(Kind);

    /// <summary>How it looks from space.</summary>
    public required PlanetLook Look { get; init; }
}

/// <summary>An asteroid field: a box of rocks.</summary>
public sealed record AsteroidField
{
    public required int Index { get; init; }

    public required string Name { get; init; }

    public required SpacePos Center { get; init; }

    /// <summary>The box's orientation; its size is <see cref="SystemGenerator.FieldSize"/>.</summary>
    public required Quaternion Rotation { get; init; }

    /// <summary>Whether it is the default start planet's near field, in sight of that planet's launch point.</summary>
    public required bool Near { get; init; }
}

public enum PointKind
{
    Star,
    Planet,
    Field,
    Station,
    Pod
}

/// <summary>
/// Somewhere the cruise drive stops: a planet, a field, or the star. A cruising ship drops out
/// when it enters the point's arrival sphere.
/// </summary>
public sealed record PointOfInterest
{
    /// <summary>Its index in <see cref="SystemLayout.Points"/> (saved for a cruise lock).</summary>
    public required int Index { get; init; }

    public required string Name { get; init; }

    public required PointKind Kind { get; init; }

    public required SpacePos Center { get; init; }

    /// <summary>The arrival sphere's radius about <see cref="Center"/> (m).</summary>
    public required double ArrivalRadius { get; init; }

    /// <summary>The planet, for a planet's point.</summary>
    public PlanetBody? Planet { get; init; }

    /// <summary>For a station's point, its planet's index; null for any other.</summary>
    public int? StationOf { get; init; }

    /// <summary>Its name with its kind, as the HUD shows it ("III, Ice"; everything but a planet stands alone).</summary>
    public string Label => Planet is PlanetBody planet ? $"{Name}, {PlanetKinds.Name(planet.Kind)}" : Name;
}

/// <summary>Everything a system holds, from <see cref="SystemGenerator.Layout"/>.</summary>
public sealed record SystemLayout
{
    /// <summary>The planets in orbit order.</summary>
    public required IReadOnlyList<PlanetBody> PlanetBodies { get; init; }

    /// <summary>
    /// The planet a player starts on when nothing else chooses (<see cref="StartSystems"/>): the
    /// innermost Temperate one, else the innermost other one a game can start on
    /// (<see cref="PlanetKinds.CanStart"/>), else null. The same whether or not anyone starts here.
    /// </summary>
    public required PlanetBody? DefaultStartPlanet { get; init; }

    /// <summary>The asteroid fields; the default start planet's near field first, when there is one.</summary>
    public required IReadOnlyList<AsteroidField> Fields { get; init; }

    /// <summary>The star, then every planet, then every field.</summary>
    public required IReadOnlyList<PointOfInterest> Points { get; init; }
}
