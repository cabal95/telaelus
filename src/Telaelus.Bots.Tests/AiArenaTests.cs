using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Telaelus.Bots.Space;
using Telaelus.Sim.Space;

namespace Telaelus.Bots.Tests;

/// <summary>The AI arena (bots.md, "AI arena"): small seeded arenas, their measures, the baseline flag, and trails.</summary>
public class AiArenaTests
{
    /// <summary>Short fights keep the suite quick; the measures under test show within two minutes.</summary>
    private static ArenaOptions Small(string teams, int fights = 20) => new()
    {
        Teams = ArenaTeams.Parse(teams),
        Fights = fights,
        MaxSeconds = 120
    };

    [Theory]
    [InlineData("1v1")]
    [InlineData("scoutv1")]
    public void ASmallArena_FliesWithNoFlips(string teams)
    {
        ArenaOptions options = Small(teams);
        ArenaSummary summary = AiArena.Summarize(options, AiArena.Run(options));

        ArenaMeasure flips = summary.Measures.Single(m => m.Name == "Flips");
        Assert.Equal(0, flips.All);
        Assert.True(flips.Held);
        Assert.Equal(20, summary.Fights);
    }

    [Fact]
    public void TheChase_Parses_Runs_AndReadsItsMeasures()
    {
        Assert.Equal(ArenaTeams.ChaseTeams, ArenaTeams.Parse("chase"));
        Assert.Equal("chase", ArenaTeams.ChaseTeams.ToString());
        ArenaOptions options = Small("chase");
        ArenaSummary summary = AiArena.Summarize(options, AiArena.Run(options));

        Assert.Equal("chase", summary.Teams);
        double? onTail = summary.Measures.Single(m => m.Name == "Pursuer on the tail share").All;
        Assert.True(onTail >= 0.3, $"the pursuer was on the tail {onTail:P0}");
        Assert.NotNull(summary.Measures.Single(m => m.Name == "Pursuer kills within 60 s").All);
    }

    [Fact]
    public void AFullRatePatrol_IsHarderToStayBehind()
    {
        ArenaOptions plain = Small("chase");
        ArenaOptions full = plain with
        {
            Settings = new[] { ("turnEffort", 1.0) }
        };
        double? before = AiArena.Summarize(plain, AiArena.Run(plain)).Measures.Single(m => m.Name == "Pursuer on the tail share").All;
        double? after = AiArena.Summarize(full, AiArena.Run(full)).Measures.Single(m => m.Name == "Pursuer on the tail share").All;

        Assert.True(after < before, $"at its full turn rate the Patrol should be harder to follow: {before:P0} then {after:P0}");
    }

    [Fact]
    public void IdenticalTeams_EachWin30To70Percent_AndFightsEnd()
    {
        // Enough fights that an even match lands outside 30 to 70% about once in a hundred sets of systems.
        ArenaOptions options = Small("1v1", fights: 40) with
        {
            MaxSeconds = 300
        };
        ArenaSummary summary = AiArena.Summarize(options, AiArena.Run(options));

        ArenaMeasure wins = summary.Measures.Single(m => m.Name == "Win share");
        Assert.InRange(wins.First!.Value, 0.3, 0.7);
        Assert.InRange(wins.Second!.Value, 0.3, 0.7);
        Assert.True(wins.All >= 0.9, $"only {wins.All:P0} of fights ended");
    }

    [Fact]
    public void A2v2_StalematesAreRare()
    {
        ArenaOptions options = Small("2v2", fights: 40) with
        {
            MaxSeconds = 300
        };
        ArenaSummary summary = AiArena.Summarize(options, AiArena.Run(options));

        // The arena's own target is under 5%, which takes a batch of 200 to tell (about 2% there); in
        // 40 fights one or two more is chance, so this only catches a clear rise.
        ArenaMeasure stalemates = summary.Measures.Single(m => m.Name == "Stalemate share");
        Assert.True(stalemates.All <= 0.1, $"{stalemates.All:P1} of fights were stalemates");
    }

    [Fact]
    public void NoAimError_HitsMore()
    {
        ArenaOptions plain = Small("1v1");
        ArenaOptions sure = plain with
        {
            Settings = new[] { ("aimError", 0.0) }
        };
        double? before = AiArena.FirstValue(AiArena.Summarize(plain, AiArena.Run(plain)), "Hit rate");
        double? after = AiArena.FirstValue(AiArena.Summarize(sure, AiArena.Run(sure)), "Hit rate");

        Assert.True(after > before, $"with no aim error the first team should hit more: {before} then {after}");
    }

    [Fact]
    public void TheSameSeed_GivesTheSameFights()
    {
        ArenaOptions options = Small("2v1", fights: 4) with
        {
            MaxSeconds = 40
        };
        string Lines() => string.Join("\n", AiArena.Run(options).Select(f => JsonSerializer.Serialize(f, AiArena.Json)));

        Assert.Equal(Lines(), Lines());
    }

    [Fact]
    public void ASetting_MovesWhatItShould()
    {
        ArenaOptions plain = Small("1v1", fights: 8);
        ArenaOptions wide = plain with
        {
            Settings = new[] { ("fireCone", 15.0) }
        };
        double? before = AiArena.FirstValue(AiArena.Summarize(plain, AiArena.Run(plain)), "Shots per ship-minute");
        double? after = AiArena.FirstValue(AiArena.Summarize(wide, AiArena.Run(wide)), "Shots per ship-minute");

        Assert.True(after > before, $"a 15 degree fire cone should fire more: {before} then {after}");
    }

    [Fact]
    public void ABaseline_FlagsAMeasureThatMoved_PastItsTolerance()
    {
        ArenaOptions options = Small("1v1", fights: 2) with
        {
            MaxSeconds = 20
        };
        ArenaSummary summary = AiArena.Summarize(options, AiArena.Run(options));
        List<ArenaMeasure> measures = summary.Measures.ToList();
        int i = measures.FindIndex(m => m.Name == "Neutral share");
        ArenaSummary nudged = summary with
        {
            Measures = measures.Select((m, k) => k == i ? m with { All = m.All + m.Tolerance / 2 } : m).ToList()
        };
        ArenaSummary moved = summary with
        {
            Measures = measures.Select((m, k) => k == i ? m with { All = m.All + m.Tolerance * 2 } : m).ToList()
        };

        Assert.Empty(AiArena.Moved(summary, summary));
        Assert.Empty(AiArena.Moved(summary, nudged));
        Assert.Equal(new[] { "Neutral share" }, AiArena.Moved(summary, moved));
        Assert.Contains("**moved**", AiArena.Markdown(moved, summary));
    }

    [Fact]
    public void ASummary_RoundTripsItsJson()
    {
        ArenaOptions options = Small("1v1", fights: 2) with
        {
            MaxSeconds = 20
        };
        string dir = Path.Combine(Path.GetTempPath(), $"arena-{Guid.NewGuid():N}");
        try
        {
            List<FightResult> fights = AiArena.Run(options);
            ArenaSummary summary = AiArena.Summarize(options, fights);
            AiArena.Write(dir, summary, fights, null);

            ArenaSummary read = AiArena.ReadSummary(Path.Combine(dir, "summary.json"));
            Assert.Equal(summary.Measures.Count, read.Measures.Count);
            Assert.Empty(AiArena.Moved(summary, read));
            Assert.Equal(2, File.ReadAllLines(Path.Combine(dir, "fights.jsonl")).Length);
            Assert.StartsWith("# AI arena: 1v1, 2 fights, seed 1", File.ReadAllText(Path.Combine(dir, "summary.md")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ATrail_IsWritten_AndTheSameForTheSameFight()
    {
        ArenaOptions options = Small("1v1", fights: 1) with
        {
            MaxSeconds = 20,
            Trails = true
        };
        string one = Path.Combine(Path.GetTempPath(), $"trails-{Guid.NewGuid():N}");
        string two = Path.Combine(Path.GetTempPath(), $"trails-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(one);
            Directory.CreateDirectory(two);
            AiArena.Run(options, one);
            AiArena.Run(options, two);

            byte[] first = File.ReadAllBytes(Path.Combine(one, "001.png"));
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, first.Take(4).ToArray());
            Assert.Equal(first, File.ReadAllBytes(Path.Combine(two, "001.png")));
        }
        finally
        {
            Directory.Delete(one, recursive: true);
            Directory.Delete(two, recursive: true);
        }
    }
}
