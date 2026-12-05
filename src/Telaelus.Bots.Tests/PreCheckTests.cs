using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Planning;
using Telaelus.Bots.Run;
using Telaelus.Sim;

namespace Telaelus.Bots.Tests;

public class PreCheckTests
{
    private const float Plenty = 5000f;

    // The empty map's HQ is centred in map cell (14, 1).
    private const int HqX = 14;
    private const int HqZ = 1;

    /// <summary>The empty map with plenty of everything a Mine and a Smelter need, and optionally Coal and a Quartz field.</summary>
    private static Simulation World(float? quartz = null, bool coal = true, int quartzZ = 12)
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.PlaceField(ResourceType.Wood, 9, 1, Plenty);
        sim.Debug.PlaceField(ResourceType.Wood, 9, 6, Plenty);
        sim.Debug.PlaceField(ResourceType.Stone, 13, 7, Plenty);
        sim.Debug.PlaceField(ResourceType.IronOre, 8, 10, Plenty);
        sim.Debug.PlaceField(ResourceType.CopperOre, 13, 10, Plenty);
        sim.Debug.PlaceField(ResourceType.Limestone, 10, 8, Plenty);
        if (coal)
        {
            sim.Debug.PlaceField(ResourceType.Coal, 12, 11, Plenty);
        }
        if (quartz is float amount)
        {
            sim.Debug.PlaceField(ResourceType.Quartz, HqX, quartzZ, amount);
        }
        return sim;
    }

    private static PreCheckResult Check(string goal, System.Func<Simulation> world, int radius = 320)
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
