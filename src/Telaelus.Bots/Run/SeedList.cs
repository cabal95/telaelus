using System;
using System.Collections.Generic;

namespace Telaelus.Bots.Run;

/// <summary>A list of seeds written as ranges and commas: <c>1-24</c>, <c>3,7,10-12</c>.</summary>
public static class SeedList
{
    public static IReadOnlyList<int> Parse(string text)
    {
        var seeds = new List<int>();
        var seen = new HashSet<int>();
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new FormatException("A seed list is empty.");
        }
        foreach (string part in text.Split(','))
        {
            string item = part.Trim();
            int dash = item.Length > 1 ? item.IndexOf('-', 1) : -1;
            if (dash > 0)
            {
                int from = ParseOne(item[..dash], text);
                int to = ParseOne(item[(dash + 1)..], text);
                if (to < from)
                {
                    throw new FormatException($"Seed range \"{item}\" runs backward.");
                }
                for (int seed = from; seed <= to; seed++)
                {
                    if (seen.Add(seed))
                    {
                        seeds.Add(seed);
                    }
                }
            }
            else
            {
                int seed = ParseOne(item, text);
                if (seen.Add(seed))
                {
                    seeds.Add(seed);
                }
            }
        }
        return seeds;
    }

    private static int ParseOne(string text, string whole)
    {
        return int.TryParse(text.Trim(), out int seed)
            ? seed
            : throw new FormatException($"Bad seed list \"{whole}\": \"{text}\" is not a whole number.");
    }

    /// <summary>Every (world seed, bot seed) pair: each world with each bot seed, worlds outermost.</summary>
    public static IReadOnlyList<(int World, int Bot)> Pairs(IReadOnlyList<int> worlds, IReadOnlyList<int> bots)
    {
        var pairs = new List<(int, int)>();
        foreach (int world in worlds)
        {
            foreach (int bot in bots)
            {
                pairs.Add((world, bot));
            }
        }
        return pairs;
    }
}
