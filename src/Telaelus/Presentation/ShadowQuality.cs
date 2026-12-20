using System;
using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// Whether this machine draws the sun's shadows reduced: a 4096 shadow map instead of the project's
/// 8192, and lighter shadows (<see cref="DayLight.ReducedShadowOpacity"/>) so the coarser edges
/// draw the eye less. Qualcomm's Direct3D 12 driver draws the 8192 map as a checkerboard of lit and
/// shadowed squares in some views, so a Qualcomm (Adreno) GPU under D3D12 gets the reduced shadows;
/// Vulkan draws the 8192 map correctly on the same GPU. <c>--shadows=reduced</c> or
/// <c>--shadows=full</c> on the game's command line overrides the check. Decided once at startup.
/// </summary>
public static class ShadowQuality
{
    /// <summary>The shadow map size on an affected machine.</summary>
    public const int ReducedSize = 4096;

    /// <summary>Whether the reduced shadows are in use.</summary>
    public static bool Reduced { get; private set; }

    /// <summary>Decides from the command line's override, else the driver and GPU, and applies the shadow map size.</summary>
    public static void Decide()
    {
        Reduced = Choose(OS.GetCmdlineUserArgs(), RenderingServer.GetCurrentRenderingDriverName(),
            RenderingServer.GetVideoAdapterVendor(), RenderingServer.GetVideoAdapterName());
        if (Reduced)
        {
            bool sixteenBits = ProjectSettings.GetSetting("rendering/lights_and_shadows/directional_shadow/16_bits", true).AsBool();
            RenderingServer.DirectionalShadowAtlasSetSize(ReducedSize, sixteenBits);
        }
    }

    /// <summary>The decision itself: the override if given, else D3D12 with a Qualcomm or Adreno adapter.</summary>
    public static bool Choose(string[] args, string driver, string vendor, string adapter)
    {
        foreach (string arg in args)
        {
            if (arg == "--shadows=reduced")
            {
                return true;
            }
            if (arg == "--shadows=full")
            {
                return false;
            }
        }
        return driver == "d3d12" && (IsQualcomm(vendor) || IsQualcomm(adapter));
    }

    private static bool IsQualcomm(string name)
    {
        return name.Contains("Qualcomm", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Adreno", StringComparison.OrdinalIgnoreCase);
    }
}
