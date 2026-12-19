using System;

namespace Telaelus.Sim.Planets;

/// <summary>
/// A planet's day: <see cref="LightHours"/> from first light to dark, centered on midday, with
/// dawn and dusk each lasting <see cref="TwilightHours"/>, the light rising or falling linearly
/// through them.
/// </summary>
public sealed record DayCycle(float LightHours, float TwilightHours)
{
    private const float HoursPerDay = 24f;

    /// <summary>The time of first light, 0 to 1 (0 midnight, 0.5 midday).</summary>
    public float Sunrise => 0.5f - LightHours / HoursPerDay / 2f;

    /// <summary>The time the light is gone, 0 to 1.</summary>
    public float Sunset => 0.5f + LightHours / HoursPerDay / 2f;

    /// <summary>The daylight at a time of day, 0 to 1: dark, rising through dawn, full, falling through dusk.</summary>
    public float DaylightAt(float timeOfDay)
    {
        float t = timeOfDay - MathF.Floor(timeOfDay);
        float twilight = TwilightHours / HoursPerDay;
        if (t <= Sunrise || t >= Sunset)
        {
            return 0f;
        }
        return Math.Min(1f, Math.Min(t - Sunrise, Sunset - t) / twilight);
    }
}
