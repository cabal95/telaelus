using System;

namespace Telaelus.Sim.Space;

/// <summary>
/// How a planet looks from space, as numbers the presentation turns into colors and shapes: which
/// of its kind's base maps it uses and how that map is turned, which palette and how it is nudged,
/// its clouds, a kind's own level (Temperate's sea, Ice's caps, Molten's lava, a Gas giant's band
/// contrast), and a Gas giant's rings. Rolled by <see cref="SystemGenerator"/> from its own random
/// stream per planet, so it changes nothing else a system rolls; not saved (it comes from the seed).
/// </summary>
public sealed record PlanetLook
{
    /// <summary>How many base maps each kind has.</summary>
    public const int Variants = 3;

    /// <summary>How many palettes each kind has.</summary>
    public const int Palettes = 4;

    /// <summary>How many cloud maps there are, shared by the kinds with weather.</summary>
    public const int CloudMaps = 3;

    /// <summary>Which of the kind's base maps (0 to <see cref="Variants"/> - 1).</summary>
    public required int Variant { get; init; }

    /// <summary>The map's turn about the planet's pole (radians, 0 to 2π).</summary>
    public required float Turn { get; init; }

    /// <summary>How far the pole leans (radians, about -0.45 to 0.45), and toward which way around (radians).</summary>
    public required float Tilt { get; init; }

    public required float TiltToward { get; init; }

    /// <summary>Which of the kind's palettes (0 to <see cref="Palettes"/> - 1).</summary>
    public required int Palette { get; init; }

    /// <summary>A nudge to the palette's hue and lightness, each -1 to 1 (the presentation scales them small).</summary>
    public required float Hue { get; init; }

    public required float Lightness { get; init; }

    /// <summary>The kind's own level, 0 to 1: Temperate's sea, Ice's caps, Barren's craters, Molten's lava, a Gas giant's band contrast.</summary>
    public required float Level { get; init; }

    /// <summary>Which cloud map (0 to <see cref="CloudMaps"/> - 1), or -1 for none.</summary>
    public required int Clouds { get; init; }

    /// <summary>How much of the planet the clouds cover, 0 to 1 (0 without clouds).</summary>
    public required float CloudCover { get; init; }

    /// <summary>The cloud map's own turn about the pole (radians).</summary>
    public required float CloudTurn { get; init; }

    /// <summary>A Gas giant's bands, counted pole to pole (0 for other kinds).</summary>
    public required int Bands { get; init; }

    /// <summary>Whether a Gas giant has rings, and their inner and outer edge (in planet radii). They lie in its equator, so they lean as its pole does.</summary>
    public required bool Rings { get; init; }

    public required float RingInner { get; init; }

    public required float RingOuter { get; init; }

    /// <summary>A planet's look, from its own stream (the system's seed with the planet's index).</summary>
    public static PlanetLook Roll(Random random, PlanetKind kind)
    {
        // Every draw is made whatever the kind, in one order, so a kind's numbers never shift another's.
        int variant = random.Next(Variants);
        float turn = random.NextSingle() * MathF.Tau;
        float tilt = (random.NextSingle() * 2f - 1f) * 0.45f;
        float tiltToward = random.NextSingle() * MathF.Tau;
        int palette = random.Next(Palettes);
        float hue = random.NextSingle() * 2f - 1f;
        float lightness = random.NextSingle() * 2f - 1f;
        float level = random.NextSingle();
        int cloudMap = random.Next(CloudMaps);
        float cover = random.NextSingle();
        float cloudTurn = random.NextSingle() * MathF.Tau;
        int bands = 6 + random.Next(9);
        bool rings = random.NextDouble() < 0.4;
        float ringInner = 1.3f + random.NextSingle() * 0.4f;
        float ringOuter = ringInner + 0.5f + random.NextSingle() * 0.9f;

        (float coverMin, float coverMax)? cloudRange = kind switch
        {
            PlanetKind.Temperate => (0.3f, 0.55f),
            PlanetKind.Ice => (0.1f, 0.3f),
            PlanetKind.Molten => (0.15f, 0.3f),
            _ => null
        };
        bool giant = kind == PlanetKind.GasGiant;
        return new PlanetLook
        {
            Variant = variant,
            Turn = turn,
            Tilt = tilt,
            TiltToward = tiltToward,
            Palette = palette,
            Hue = hue,
            Lightness = lightness,
            Level = level,
            Clouds = cloudRange is null ? -1 : cloudMap,
            CloudCover = cloudRange is (float min, float max) ? min + cover * (max - min) : 0f,
            CloudTurn = cloudTurn,
            Bands = giant ? bands : 0,
            Rings = giant && rings,
            RingInner = giant && rings ? ringInner : 0f,
            RingOuter = giant && rings ? ringOuter : 0f
        };
    }
}
