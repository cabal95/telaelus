using Telaelus.Sim.Planets;
using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// The world's one light by the time of day. By day it is the sun, crossing the sky: low in the
/// east at first light, at the art style's angle at midday, low in the west at dark, white at
/// midday and warm when low. By night it is a dim blue moonlight held at the midday angle. Through
/// dawn and dusk its direction and color blend between the two by the daylight, so nothing jumps.
/// Its shadows are slightly blurred (with the project's soft shadow filter) so their edges glide as
/// it turns, and let a fifth of the sun through (a third with reduced shadows, ShadowQuality), so what they cover still shows. There is no ambient light (art-style.md).
/// </summary>
public static class DayLight
{
    private static readonly Color Noon = new(1f, 1f, 1f);
    private static readonly Color LowSun = new(1f, 0.74f, 0.52f);
    private static readonly Color Moon = new(0.56f, 0.64f, 0.88f);
    private const float MoonEnergy = 0.76f;

    /// <summary>The art style's angle: the sun at midday and the moon all night (elevation and yaw, degrees).</summary>
    public const float MiddayElevation = 50f;
    public const float MiddayYaw = -40f;

    /// <summary>The sun's elevation at first light and at dark.</summary>
    public const float LowElevation = 20f;

    /// <summary>How far the sun stands east of the midday yaw at first light (and west at dark).</summary>
    public const float YawSwing = 60f;

    /// <summary>The shadows' blur, softening their edges with the soft shadow filter.</summary>
    public const float ShadowBlur = 1.5f;

    /// <summary>How much of the sun a shadow blocks: a fifth gets through, so the ground and walls under it still show.</summary>
    public const float ShadowOpacity = 0.8f;

    /// <summary>The shadow opacity with reduced shadows (<see cref="ShadowQuality"/>): a third gets through, so their coarser edges draw the eye less.</summary>
    public const float ReducedShadowOpacity = 0.67f;

    public static void Apply(DirectionalLight3D light, float timeOfDay, DayCycle day)
    {
        float daylight = day.DaylightAt(timeOfDay);
        // How far the sun is through the lit part of the day, and how high it stands: 0 at the horizon, 1 at midday.
        float along = Mathf.Clamp((timeOfDay - day.Sunrise) / (day.Sunset - day.Sunrise), 0f, 1f);
        float height = Mathf.Sin(Mathf.Pi * along);
        Color sunColor = LowSun.Lerp(Noon, Mathf.Clamp(height * 1.6f, 0f, 1f));
        light.LightColor = Moon.Lerp(sunColor, daylight);
        light.LightEnergy = Mathf.Lerp(MoonEnergy, 1f, daylight);

        (float elevation, float yaw) = SunAngle(along);
        light.RotationDegrees = new Vector3(
            -Mathf.Lerp(MiddayElevation, elevation, daylight),
            Mathf.Lerp(MiddayYaw, yaw, daylight),
            0f);
        light.ShadowBlur = ShadowBlur;
        light.ShadowEnabled = ShadowQuality.On;
        light.ShadowOpacity = ShadowQuality.Reduced ? ReducedShadowOpacity : ShadowOpacity;
        // The four shadow splits divide the camera's depth range, which the camera fits to the
        // ground in view (CameraRig.FitDepthToGround). The ground starts about 40 to 60 percent of
        // the way out, so the first split takes the empty air before it and three share the ground.
        light.DirectionalShadowSplit1 = 0.4f;
        light.DirectionalShadowSplit2 = 0.6f;
        light.DirectionalShadowSplit3 = 0.8f;
        // Godot fades shadows out over the far end of that range by default, which is the top of
        // the view: they stay to the end.
        light.DirectionalShadowFadeStart = 1f;
    }

    /// <summary>The sun's elevation and yaw (degrees) a fraction through the lit day: an even sweep east to west, highest at midday.</summary>
    public static (float Elevation, float Yaw) SunAngle(float along)
    {
        float elevation = Mathf.Lerp(LowElevation, MiddayElevation, Mathf.Sin(Mathf.Pi * along));
        // Godot's yaw turns counterclockwise seen from above: east of midday is the larger yaw.
        float yaw = MiddayYaw + YawSwing * (1f - 2f * along);
        return (elevation, yaw);
    }
}
