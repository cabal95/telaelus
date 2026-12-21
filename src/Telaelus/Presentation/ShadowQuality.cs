using System;
using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// How the sun's shadows are drawn: Full (the project's 8192 shadow map), Reduced (a 4096 map, and
/// lighter shadows, <see cref="DayLight.ReducedShadowOpacity"/>, so the coarser edges draw the eye
/// less), or Off. The player's Shadows setting (options.md) chooses; its default on a machine comes
/// from <see cref="Detect"/>: Qualcomm's Direct3D 12 driver draws the 8192 map as a checkerboard of
/// lit and shadowed squares in some views, so a Qualcomm (Adreno) GPU under D3D12 defaults to
/// Reduced (Vulkan draws the 8192 map correctly on the same GPU). <c>--shadows=full</c>,
/// <c>--shadows=reduced</c>, or <c>--shadows=off</c> on the game's command line overrides the
/// setting for that run.
/// </summary>
public static class ShadowQuality
{
    /// <summary>The shadow map size when reduced.</summary>
    public const int ReducedSize = 4096;

    /// <summary>The shadows in use.</summary>
    public static ShadowSetting Current { get; private set; } = ShadowSetting.Full;

    /// <summary>Whether the reduced shadows are in use.</summary>
    public static bool Reduced => Current == ShadowSetting.Reduced;

    /// <summary>Whether the sun casts shadows at all.</summary>
    public static bool On => Current != ShadowSetting.Off;

    /// <summary>Uses a setting (or the command line's override) and sizes the shadow map for it.</summary>
    public static void Apply(ShadowSetting setting)
    {
        Current = Override(OS.GetCmdlineUserArgs()) ?? setting;
        bool sixteenBits = ProjectSettings.GetSetting("rendering/lights_and_shadows/directional_shadow/16_bits", true).AsBool();
        int full = ProjectSettings.GetSetting("rendering/lights_and_shadows/directional_shadow/size", 8192).AsInt32();
        RenderingServer.DirectionalShadowAtlasSetSize(Reduced ? ReducedSize : full, sixteenBits);
    }

    /// <summary>This machine's default: Reduced for a Qualcomm or Adreno adapter under D3D12, else Full.</summary>
    public static ShadowSetting Detect()
    {
        return Affected(RenderingServer.GetCurrentRenderingDriverName(), RenderingServer.GetVideoAdapterVendor(),
            RenderingServer.GetVideoAdapterName()) ? ShadowSetting.Reduced : ShadowSetting.Full;
    }

    /// <summary>The command line's <c>--shadows=</c>, if given.</summary>
    public static ShadowSetting? Override(string[] args)
    {
        foreach (string arg in args)
        {
            switch (arg)
            {
                case "--shadows=full":
                    return ShadowSetting.Full;
                case "--shadows=reduced":
                    return ShadowSetting.Reduced;
                case "--shadows=off":
                    return ShadowSetting.Off;
            }
        }
        return null;
    }

    /// <summary>Whether the driver and GPU draw the full shadow map wrong: D3D12 with a Qualcomm or Adreno adapter.</summary>
    public static bool Affected(string driver, string vendor, string adapter)
    {
        return driver == "d3d12" && (IsQualcomm(vendor) || IsQualcomm(adapter));
    }

    private static bool IsQualcomm(string name)
    {
        return name.Contains("Qualcomm", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Adreno", StringComparison.OrdinalIgnoreCase);
    }
}
