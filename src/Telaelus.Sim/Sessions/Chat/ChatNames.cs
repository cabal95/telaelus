using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Telaelus.Sim.Sessions.Chat;

/// <summary>
/// How commands name things: the game's own name in lowercase with each run of whitespace (and a
/// comma) as one <c>_</c> ("Hull Plate" is <c>hull_plate</c>, "Field B" is <c>field_b</c>). Matching
/// ignores case; a miss suggests the nearest names. See docs/blueprints/chat.md.
/// </summary>
public static class ChatNames
{
    /// <summary>The most choices the completion list shows.</summary>
    public const int Shown = 8;

    /// <summary>A display name as commands write it.</summary>
    public static string Of(string name)
    {
        var text = new StringBuilder(name.Length);
        bool gap = false;
        foreach (char c in name.Trim())
        {
            if (char.IsWhiteSpace(c) || c == ',')
            {
                gap = text.Length > 0;
                continue;
            }
            if (gap)
            {
                text.Append('_');
                gap = false;
            }
            text.Append(char.ToLowerInvariant(c));
        }
        return text.ToString();
    }

    /// <summary>The thing a typed word names, from (command name, thing) pairs; null when none matches.</summary>
    public static T? Find<T>(IEnumerable<(string Name, T Value)> all, string typed) where T : struct
    {
        string want = typed.ToLowerInvariant();
        foreach ((string name, T value) in all)
        {
            if (name == want)
            {
                return value;
            }
        }
        return null;
    }

    /// <summary>The choices for a partly typed word: names that start with it first, then names that contain it, at most <see cref="Shown"/>.</summary>
    public static IReadOnlyList<string> Complete(IEnumerable<string> names, string typed)
    {
        string want = typed.ToLowerInvariant();
        List<string> all = names.Distinct().ToList();
        return all.Where(n => n.StartsWith(want, StringComparison.Ordinal))
            .Concat(all.Where(n => !n.StartsWith(want, StringComparison.Ordinal) && n.Contains(want, StringComparison.Ordinal)))
            .Take(Shown)
            .ToList();
    }

    /// <summary>
    /// The names near a miss, nearest first (the longest shared start, then the fewest edits), at
    /// most three: only names that share its first two letters or are one edit from it.
    /// </summary>
    public static IReadOnlyList<string> Nearest(IEnumerable<string> names, string typed)
    {
        string want = typed.ToLowerInvariant();
        return names.Distinct()
            .Where(n => SharedStart(n, want) >= 2 || Edits(n, want) <= 1)
            .OrderByDescending(n => SharedStart(n, want))
            .ThenBy(n => Edits(n, want))
            .Take(3)
            .ToList();
    }

    /// <summary>"Did you mean a, b or c?" for a miss, or nothing with no names.</summary>
    public static string Suggest(IEnumerable<string> names, string typed)
    {
        IReadOnlyList<string> near = Nearest(names, typed);
        return near.Count switch
        {
            0 => "",
            1 => $" Did you mean {near[0]}?",
            _ => $" Did you mean {string.Join(", ", near.Take(near.Count - 1))} or {near[^1]}?"
        };
    }

    private static int SharedStart(string a, string b)
    {
        int n = 0;
        while (n < a.Length && n < b.Length && a[n] == b[n])
        {
            n++;
        }
        return n;
    }

    private static int Edits(string a, string b)
    {
        var row = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++)
        {
            row[j] = j;
        }
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }
        return row[b.Length];
    }
}
