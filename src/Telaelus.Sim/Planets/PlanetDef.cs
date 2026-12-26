using System;
using System.Collections.Generic;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Sim.Planets;

/// <summary>
/// A planet's rules: its biome mix, where each biome's weight sets its share of the planet's area
/// (a biome's share is its weight over the sum of all weights), and its day: the light's shape
/// (<see cref="Day"/>, in hours of a 24-hour day) and how long the whole day lasts.
/// </summary>
public sealed record PlanetDef(string Name, IReadOnlyDictionary<BiomeType, int> BiomeWeights, DayCycle Day)
{
    /// <summary>Seconds of game time in a day and night: <see cref="Simulation.DayLength"/> (600) on the starter planet.</summary>
    public float DaySeconds { get; init; } = Simulation.DayLength;

    /// <summary>
    /// A motherlode kind that forms here beside those of the planet's biomes, for what its fields
    /// lack; every world of the planet holds one the player can walk to (<see cref="Generation.WorldGenerator.SureMotherlode"/>).
    /// </summary>
    public MotherlodeType? OwnMotherlode { get; init; }

    /// <summary>
    /// A Highlands cell is Grass where its patch noise is below this, so a lower level leaves less
    /// grass: -0.3 makes about a fifth of the Highlands Grass, -0.58 about 3%.
    /// </summary>
    public float HighlandsGrass { get; init; } = -0.3f;

    /// <summary>The share of the Highlands' fields that are dead trees (Wood) in place of the biome's own deposits.</summary>
    public float HighlandsDeadTrees { get; init; }

    public float Share(BiomeType biome)
    {
        int total = 0;
        foreach (int weight in BiomeWeights.Values)
        {
            total += weight;
        }
        return BiomeWeights.TryGetValue(biome, out int w) && total > 0 ? (float)w / total : 0f;
    }
}

/// <summary>
/// The planets' biome mixes, one per landable kind of planet: Temperate's (the
/// starter mix), Barren's (dry and rocky: ores, no Grassland, and little wood or water), and Ice's (cold and wet). A
/// planet's day length is set where its def is made (<see cref="WithDay"/>), from its size.
/// </summary>
public static class PlanetDefs
{
    /// <summary>A def by its name, as saves keep it (an unknown name, as from an older save, is the starter planet's).</summary>
    public static PlanetDef Named(string? name)
    {
        return name == Barren.Name ? Barren : name == Ice.Name ? Ice : Starter;
    }

    /// <summary>The def a name gives, whatever its case, or null when no planet has it.</summary>
    public static PlanetDef? Find(string name)
    {
        return Array.Find(new[] { Starter, Barren, Ice }, def => string.Equals(def.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A def with its day lasting the given seconds (the same def when it already does).</summary>
    public static PlanetDef WithDay(PlanetDef def, float daySeconds)
    {
        return def.DaySeconds == daySeconds ? def : def with
        {
            DaySeconds = daySeconds
        };
    }

    public static PlanetDef Barren { get; } = new("Barren", new Dictionary<BiomeType, int>
    {
        [BiomeType.Highlands] = 35,
        [BiomeType.Desert] = 35,
        [BiomeType.Tundra] = 5,
        [BiomeType.Volcanic] = 20
    }, new DayCycle(LightHours: 14f, TwilightHours: 1.5f))
    {
        HighlandsGrass = -0.58f,
        HighlandsDeadTrees = 1f / 13f
    };

    public static PlanetDef Ice { get; } = new("Ice", new Dictionary<BiomeType, int>
    {
        [BiomeType.Grassland] = 5,
        [BiomeType.Forest] = 10,
        [BiomeType.Highlands] = 20,
        [BiomeType.Ocean] = 25,
        [BiomeType.Tundra] = 40
    }, new DayCycle(LightHours: 14f, TwilightHours: 1.5f))
    {
        // No field in this mix holds the Crude Oil and Sulfur a first launch needs.
        OwnMotherlode = MotherlodeType.TarPit
    };

    public static PlanetDef Starter { get; } = new("Starter", new Dictionary<BiomeType, int>
    {
        [BiomeType.Grassland] = 25,
        [BiomeType.Forest] = 20,
        [BiomeType.Highlands] = 15,
        [BiomeType.Ocean] = 12,
        [BiomeType.Desert] = 10,
        [BiomeType.Swamp] = 8,
        [BiomeType.Tundra] = 6,
        [BiomeType.Volcanic] = 4
    }, new DayCycle(LightHours: 14f, TwilightHours: 1.5f));
}
