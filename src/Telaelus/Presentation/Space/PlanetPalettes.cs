using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation.Space;

/// <summary>
/// The colors a planet's look picks from: <see cref="PlanetLook.Palettes"/> palettes per kind, each
/// seven colors whose meaning the kind sets (planet.gdshader), with the kind's atmosphere and cloud
/// colors and its rings' two colors. A planet's hue and lightness nudge shift its palette a little,
/// so two planets on the same palette still differ.
/// </summary>
public static class PlanetPalettes
{
    /// <summary>One palette: the seven slots, the atmosphere and its strength, the clouds, and the rings' colors.</summary>
    public sealed record Palette(Color[] Slots, Color Atmosphere, float AtmosphereStrength, Color Clouds, Color RingA, Color RingB);

    private static Color C(string hex) => new(hex);

    private static readonly Palette[] Temperate =
    {
        // deep sea, shallow sea, lush, dry, highland, peak, cap
        new(new[] { C("0e2a52"), C("1f5f8f"), C("3d6b2f"), C("8a7a4a"), C("6b5a44"), C("d8d4cc"), C("f2f5f7") }, C("5a8fe0"), 0.7f, C("ffffff"), default, default),
        new(new[] { C("0b3046"), C("1c6f80"), C("4f7a33"), C("a08d55"), C("5e5444"), C("cfcac0"), C("eef3f5") }, C("62a0d8"), 0.65f, C("f8fbff"), default, default),
        new(new[] { C("13234f"), C("2a4f96"), C("2f5e3a"), C("6f7445"), C("54503f"), C("e0ddd6"), C("f5f7fa") }, C("6688ee"), 0.75f, C("ffffff"), default, default),
        new(new[] { C("102c3c"), C("2a6a6a"), C("5c7a3a"), C("b09a62"), C("7a604a"), C("d6ccbc"), C("eef0f2") }, C("70a8d0"), 0.6f, C("f4f6f8"), default, default),
    };

    private static readonly Palette[] Barren =
    {
        // lowland, plains, highland, patches, crater floor, crater rim, (unused)
        new(new[] { C("5a4a3c"), C("8a7560"), C("b5a48a"), C("7a5a44"), C("3e342c"), C("c8baa2"), C("000000") }, C("c8a882"), 0.25f, default, default, default),
        new(new[] { C("4a4642"), C("757069"), C("a39e95"), C("5e5650"), C("2e2c2a"), C("bdb8ae"), C("000000") }, C("b0aaa0"), 0.15f, default, default, default),
        new(new[] { C("6a3e2c"), C("9a5c3e"), C("c08a64"), C("7e4a34"), C("43281e"), C("d2a582"), C("000000") }, C("d08a5c"), 0.3f, default, default, default),
        new(new[] { C("524c3e"), C("837a62"), C("ada386"), C("6a6450"), C("38342a"), C("c4bca2"), C("000000") }, C("bcae8a"), 0.2f, default, default, default),
    };

    private static readonly Palette[] Ice =
    {
        // frozen sea, sea ice edge, ice, high ice, cracks, dusty patches, (unused)
        new(new[] { C("3a5a74"), C("7d9fb8"), C("dfe8ef"), C("f7fafc"), C("6a9cc4"), C("c6c2b8"), C("000000") }, C("a8dcf0"), 0.55f, C("f4f8fb"), default, default),
        new(new[] { C("2e4a64"), C("6f8ea6"), C("d2dee8"), C("eef3f7"), C("5a86b0"), C("b8b6b0"), C("000000") }, C("9ccce8"), 0.5f, C("eef3f7"), default, default),
        new(new[] { C("445a66"), C("8aa2ae"), C("e6ecee"), C("fbfcfc"), C("7aa8c0"), C("cfc8ba"), C("000000") }, C("b4e4ee"), 0.6f, C("f8fafb"), default, default),
        new(new[] { C("34506a"), C("7895b0"), C("d8e2ee"), C("f2f6fb"), C("8090c8"), C("bcbcc6"), C("000000") }, C("a8c8f4"), 0.55f, C("f0f4fa"), default, default),
    };

    private static readonly Palette[] Molten =
    {
        // dark crust, high crust, cooling crust, lava, hottest lava, (unused), (unused)
        new(new[] { C("1a1412"), C("3a2e28"), C("5a2a1a"), C("ff5a14"), C("ffd060"), C("000000"), C("000000") }, C("ff7a3a"), 0.55f, C("4a403c"), default, default),
        new(new[] { C("16110f"), C("2e2622"), C("4e2418"), C("ff3c0a"), C("ffb040"), C("000000"), C("000000") }, C("ff5a28"), 0.5f, C("3e3634"), default, default),
        new(new[] { C("201a18"), C("443830"), C("6a3420"), C("ff7a1e"), C("ffe080"), C("000000"), C("000000") }, C("ff9a50"), 0.6f, C("564a44"), default, default),
        new(new[] { C("14121a"), C("2c2834"), C("4a2240"), C("ff3a5a"), C("ffb0a0"), C("000000"), C("000000") }, C("ff6a7a"), 0.5f, C("403a44"), default, default),
    };

    private static readonly Palette[] GasGiant =
    {
        // band colors a to d, storm, storm eye, (unused)
        new(new[] { C("c9a77c"), C("e8d6b4"), C("a8784e"), C("f2e8d6"), C("b8502c"), C("e08a5a"), C("000000") }, C("e8c89a"), 0.5f, default, C("d8c8a8"), C("9a8a70")),
        new(new[] { C("4a8a92"), C("8cc4c4"), C("2e6a7a"), C("c4e4e2"), C("f0f4f2"), C("ffffff"), C("000000") }, C("86c8d8"), 0.55f, default, C("b8d4d8"), C("6a8a90")),
        new(new[] { C("8e9cc4"), C("c8d0ea"), C("5e6aa0"), C("e6e8f4"), C("3a4a8a"), C("8a98d8"), C("000000") }, C("9aaaee"), 0.55f, default, C("ccd0e0"), C("7a809a")),
        new(new[] { C("d2b278"), C("eedcac"), C("b88a4a"), C("f4ecd2"), C("e8e0c8"), C("fffaf0"), C("000000") }, C("f0d49a"), 0.5f, default, C("e8dcc0"), C("a89470")),
    };

    /// <summary>The palette a look picks, shifted by its hue and lightness nudge.</summary>
    public static Palette For(PlanetKind kind, PlanetLook look)
    {
        Palette[] palettes = kind switch
        {
            PlanetKind.Barren => Barren,
            PlanetKind.Ice => Ice,
            PlanetKind.Molten => Molten,
            PlanetKind.GasGiant => GasGiant,
            _ => Temperate
        };
        Palette palette = palettes[look.Palette % palettes.Length];
        float hue = look.Hue * 0.03f;
        float lightness = look.Lightness * 0.08f;
        var slots = new Color[palette.Slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i] = Nudge(palette.Slots[i], hue, lightness);
        }
        return palette with
        {
            Slots = slots,
            RingA = Nudge(palette.RingA, hue, lightness),
            RingB = Nudge(palette.RingB, hue, lightness)
        };
    }

    private static Color Nudge(Color color, float hue, float lightness)
    {
        color.ToHsv(out float h, out float s, out float v);
        return Color.FromHsv(Mathf.PosMod(h + hue, 1f), s, Mathf.Clamp(v * (1f + lightness), 0f, 1f));
    }
}
