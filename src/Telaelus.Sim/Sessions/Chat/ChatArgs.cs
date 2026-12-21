using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Telaelus.Sim.Sessions.Chat;

/// <summary>Reading a command's arguments: numbers, <c>max</c>, durations, and names, each failing with the command's usage.</summary>
internal static class ChatArgs
{
    /// <summary>The argument at a place, or null past the end.</summary>
    public static string? At(IReadOnlyList<string> args, int index) => index < args.Count ? args[index] : null;

    /// <summary>The argument at a place, or a refusal showing the usage when it is missing.</summary>
    public static string Required(IReadOnlyList<string> args, int index, string usage) =>
        At(args, index) ?? throw new ChatError($"Usage: {usage}");

    /// <summary>A number of 0 or more.</summary>
    public static float Number(string word, string usage)
    {
        if (float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && value >= 0f && float.IsFinite(value))
        {
            return value;
        }
        throw new ChatError($"{word} is not a number. Usage: {usage}");
    }

    /// <summary>A number of 0 or more, or null for <c>max</c> (or <paramref name="most"/>, such as <c>all</c>).</summary>
    public static float? NumberOrMax(string word, string usage, string most = "max") =>
        word.Equals(most, StringComparison.OrdinalIgnoreCase) ? null : Number(word, usage);

    /// <summary>A duration in seconds: "90", "90s", "10m", or "2h".</summary>
    public static double Duration(string word, string usage)
    {
        string text = word.ToLowerInvariant();
        double scale = text[^1] switch
        {
            'h' => 3600,
            'm' => 60,
            's' => 1,
            _ => 0
        };
        string digits = scale > 0 ? text[..^1] : text;
        if (double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value >= 0 && double.IsFinite(value))
        {
            return value * (scale > 0 ? scale : 1);
        }
        throw new ChatError($"{word} is not a duration (90s, 10m, 2h). Usage: {usage}");
    }

    /// <summary>The thing a word names among (name, thing) pairs, or a refusal suggesting the nearest names.</summary>
    public static T Named<T>(IReadOnlyList<(string Name, T Value)> all, string word, string what) where T : struct =>
        ChatNames.Find(all, word) ?? throw new ChatError($"No {what} {word.ToLowerInvariant()}.{ChatNames.Suggest(all.Select(a => a.Name), word)}");

    /// <summary>An amount as the HUD writes it ("1,250", "12.5").</summary>
    public static string Amount(double amount) => amount.ToString("#,0.##", CultureInfo.InvariantCulture);
}
