using System;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Planning;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Bots.Tests;

public class PreCheckTests
{
    private const float Plenty = 5000f;

    // The empty map's HQ (fine x 84..93, z 2..17) is centred in map cell (22, 2).
    private const int HqX = 22;
    private const int HqZ = 2;

    /// <summary>The empty map with plenty of everything a Mine and a Smelter need, and optionally Coal and a Quartz field.</summary>
    private static Simulation World(float? quartz = null, bool coal = true, int quartzZ = HqZ + 11)
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.PlaceField(ResourceType.Wood, 17, 2, Plenty);
        sim.Debug.PlaceField(ResourceType.Wood, 17, 7, Plenty);
        sim.Debug.PlaceField(ResourceType.Stone, 21, 8, Plenty);
        sim.Debug.PlaceField(ResourceType.IronOre, 16, 11, Plenty);
        sim.Debug.PlaceField(ResourceType.CopperOre, 21, 11, Plenty);
        sim.Debug.PlaceField(ResourceType.Limestone, 18, 9, Plenty);
        if (coal)
        {
            sim.Debug.PlaceField(ResourceType.Coal, 20, 12, Plenty);
        }
        if (quartz is float amount)
        {
            sim.Debug.PlaceField(ResourceType.Quartz, HqX, quartzZ, amount);
        }
        return sim;
    }

    private static PreCheckResult Check(string goal, Func<Simulation> world, int radius = 320)
    {
        return PreCheck.Of(Goal.Parse(goal), world, radius, InputPreferences.None);
    }

    [Fact]
    public void TooLittleOfAResourceInReachIsUnwinnableAndEnoughPasses()
    {
        double needed = BillOfMaterials.For(Goal.Parse("item:Quartz:50")).Raw.First(r => r.Resource == ResourceType.Quartz).Total;

        PreCheckResult shortOf = Check("item:Quartz:50", () => World(quartz: (float)needed - 10));
        PreCheckResult enough = Check("item:Quartz:50", () => World(quartz: (float)needed));

        Assert.False(shortOf.Winnable);
        Assert.Equal($"Quartz: need {needed:0}, {needed - 10:0} in reach (1 field, nearest 11 map cells)", shortOf.Blocker);
        Assert.True(enough.Winnable, enough.Blocker);
    }

    /// <summary>A player may only be started on a kind of planet whose own ground can launch the first ship.</summary>
    [Fact]
    public void AFirstLaunch_IsWinnable_OnEveryKindOfPlanetAPlayerCanStartOn()
    {
        foreach (PlanetKind kind in Enum.GetValues<PlanetKind>().Where(PlanetKinds.CanStart))
        {
            // The first such planet a server seed starts its player on.
            PlanetBody planet = Enumerable.Range(1, 200).Select(server => StartRules.Default(server))
                .Select(start => SystemGenerator.Layout(start.System).PlanetBodies[start.Planet])
                .First(p => p.Kind == kind);
            for (int seed = 1; seed <= 3; seed++)
            {
                int world = seed;
                PreCheckResult check = Check("launch", () => new Simulation(WorldSettings.Generated(world, Session.PlanetDefOf(planet))));
                Assert.True(check.Winnable, $"{kind} world {world}: {check.Blocker}");
            }
        }
    }

    [Fact]
    public void NoFieldInReachIsUnwinnableAndTheRunEndsAtOnce()
    {
        var spec = new RunSpec(Goal.Parse("item:Quartz:5"), 1, 1);

        RunReport report = BotRun.Play(spec, () => World());

        Assert.Equal(RunOutcome.Unwinnable, report.Outcome);
        Assert.Equal(0, report.GameSeconds);
        Assert.StartsWith("Quartz: need ", report.Blocker);
        Assert.EndsWith(", none within 327 map cells", report.Blocker);
    }

    [Fact]
    public void ShortOfCoalWithWoodInReachPassesByWayOfCharcoal()
    {
        PreCheckResult result = Check("item:Iron:10", () => World(coal: false));

        Assert.True(result.Winnable, result.Blocker);
        Assert.Contains("Charcoal", result.Preferences);
        Assert.DoesNotContain(result.Lines, l => l.Resource == "Coal" && l.Needed > 0);
    }

    [Fact]
    public void AFieldCountsOnlyWithinTheRadiusPlusTheSightMargin()
    {
        const int radius = 5;
        int reach = radius + PreCheck.SightMargin;

        PreCheckResult inside = Check("item:Quartz:1", () => World(quartz: Plenty, quartzZ: HqZ + reach), radius);
        PreCheckResult outside = Check("item:Quartz:1", () => World(quartz: Plenty, quartzZ: HqZ + reach + 1), radius);

        Assert.True(inside.Winnable, inside.Blocker);
        Assert.False(outside.Winnable);
        Assert.Contains("Quartz", outside.Blocker);
    }

    [Fact]
    public void AGeneratedWorldPassesTheLaunch()
    {
        PreCheckResult result = Check("launch", () => new Simulation(WorldSettings.Generated(1)));

        Assert.True(result.Winnable, result.Blocker);
        Assert.Contains(result.Lines, l => l.Resource == "Rare Earths" && l.Fields > 0);
    }
}
