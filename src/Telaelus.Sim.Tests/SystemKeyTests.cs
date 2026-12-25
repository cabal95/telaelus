using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>Which system: the key, its unique name and back, its content seed, and the systems players start in.</summary>
public class SystemKeyTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    [InlineData(987654321)]
    public void EverySystemOnAServer_HasItsOwnNameAndContentSeed_AndTheNameLeadsBack(int serverSeed)
    {
        var names = new HashSet<string>();
        var seeds = new HashSet<int>();
        for (int id = 0; id < SystemKey.Count; id++)
        {
            var key = new SystemKey(serverSeed, (ushort)id);
            Assert.True(names.Add(key.Name), $"{key} repeats a name");
            Assert.True(seeds.Add(key.ContentSeed), $"{key} repeats a content seed");
            Assert.Equal((ushort)id, SystemNames.IdOf(serverSeed, key.Name));
        }
        Assert.Equal(65_536, names.Count);
    }

    /// <summary>A change here renames every player's systems.</summary>
    [Theory]
    [InlineData(1, 0, "Woven Ruin", 283320459)]
    [InlineData(1, 3, "Sable Reef", -1148934689)]
    [InlineData(1, 65535, "Soft Meadow", 2000677589)]
    [InlineData(-77, 0, "Wild Fountain", 1163144500)]
    public void ASystemsNameAndContentSeed_NeverChange(int serverSeed, int id, string name, int contentSeed)
    {
        var key = new SystemKey(serverSeed, (ushort)id);

        Assert.Equal(name, key.Name);
        Assert.Equal(contentSeed, key.ContentSeed);
    }

    [Fact]
    public void AName_IsFoundWhateverItsCaseAndSpacing_AndAnUnknownOneIsNot()
    {
        var key = new SystemKey(5, 41_207);

        Assert.True(SystemKey.TryFind(5, "  " + key.Name.ToUpperInvariant().Replace(" ", "   "), out SystemKey found));
        Assert.Equal(key, found);
        Assert.False(SystemKey.TryFind(5, "Amber", out _));
        Assert.False(SystemKey.TryFind(5, "Amber Nowhere", out _));
        Assert.False(SystemKey.TryFind(5, key.Name + " Prime", out _));
        Assert.False(SystemKey.TryFind(5, "", out _));
    }

    [Fact]
    public void TheWords_AreShortPlainAndUnique_AndNoneIsAResourceOrAPlanetKind()
    {
        Assert.Equal(256, SystemNames.Adjectives.Count);
        Assert.Equal(256, SystemNames.Places.Count);
        string[] all = SystemNames.Adjectives.Concat(SystemNames.Places).ToArray();
        Assert.Equal(all.Length, all.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(all, word => Assert.Matches("^[A-Z][a-z]{2,9}$", word));

        var taken = Enum.GetValues<ResourceType>().Select(t => ResourceDefs.For(t).Name)
            .Concat(Enum.GetValues<PlanetKind>().Select(PlanetKinds.Name))
            .Append("Home")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(all, taken.Contains);
    }

    [Fact]
    public void AThousandPlayers_StartInAThousandSystems_EachWithAStartPlanet()
    {
        var systems = new HashSet<SystemKey>();
        for (int player = 0; player < 1_000; player++)
        {
            SystemKey key = StartSystems.Pick(3, player);
            Assert.True(systems.Add(key), $"player {player} shares {key}");
            Assert.NotNull(SystemGenerator.Layout(key).DefaultStartPlanet);
        }
    }

    /// <summary>A change here moves every new game with a known seed.</summary>
    [Theory]
    [InlineData(1, 0, 46637)]
    [InlineData(1, 1, 8721)]
    [InlineData(2, 0, 15752)]
    [InlineData(-5, 0, 60182)]
    public void APlayersStartSystem_NeverChanges(int serverSeed, int player, int id)
    {
        Assert.Equal(new SystemKey(serverSeed, (ushort)id), StartSystems.Pick(serverSeed, player));
    }

    [Fact]
    public void ANegativePlayer_HasNoStart()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StartSystems.Pick(1, -1));
    }

    /// <summary>The first draws of each kind: a change here moves everything in every system.</summary>
    [Fact]
    public void SystemRandom_DrawsNeverChange()
    {
        var random = new SystemRandom(12345);
        var bytes = new byte[4];

        var draws = new List<string>
        {
            $"{random.Next()}",
            $"{random.Next(100)}",
            $"{random.Next(-50, 50)}",
            $"{random.NextInt64()}",
            $"{random.NextInt64(1_000_000_000_000)}",
            $"{random.NextInt64(-10, 10)}",
            FormattableString.Invariant($"{random.NextDouble():R}"),
            FormattableString.Invariant($"{random.NextSingle():R}")
        };
        random.NextBytes(bytes);
        draws.Add(Convert.ToHexString(bytes));

        Assert.Equal("285786412 20 -39 1624400058535354724 506880215507 -4 0.12265221496336498 0.43145853 7ADE2F61", string.Join(" ", draws));
    }

    [Fact]
    public void SystemRandom_StaysInRange_AndCoversIt()
    {
        var random = new SystemRandom(9);
        var seen = new HashSet<int>();
        for (int i = 0; i < 2_000; i++)
        {
            int value = random.Next(-3, 4);
            Assert.InRange(value, -3, 3);
            seen.Add(value);
            Assert.InRange(random.NextDouble(), 0.0, 0.9999999999999999);
            Assert.InRange(random.NextSingle(), 0f, 0.99999994f);
        }
        Assert.Equal(7, seen.Count);
        Assert.Equal(0, random.Next(0));
        Assert.Equal(5, random.Next(5, 5));
        Assert.InRange(random.Next(int.MinValue, int.MaxValue), int.MinValue, int.MaxValue - 1);
    }
}
