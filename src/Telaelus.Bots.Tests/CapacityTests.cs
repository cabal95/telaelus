using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

/// <summary>
/// Capacity on the empty map (HQ in the corner at fine cells 84..93, 2..17), the goal's plan
/// already built, so only the capacity rules act.
/// </summary>
public class CapacityTests
{
    private const int GeneratorX = 60;
    private const int GeneratorZ = 4;

    /// <summary>An Iron Ore field with a Mine and a forest with a Lumber Camp (the plan for Iron), and a Burner Generator.</summary>
    private static Simulation Base()
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.TeleportPlayer(44f, 14f);
        sim.Debug.PlaceField(ResourceType.IronOre, 12, 1);
        sim.Debug.PlaceField(ResourceType.Wood, 12, 6);
        sim.Debug.PlaceBuilding(BuildingType.Mine, 53, 4, Facing.South);
        sim.Debug.PlaceBuilding(BuildingType.LumberCamp, 53, 20, Facing.South);
        sim.Debug.PlaceBuilding(BuildingType.Smelter, 66, 20, Facing.South);
        sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, GeneratorX, GeneratorZ, Facing.South);
        sim.Debug.SeedStockpile(ResourceType.Iron, 5f);
        return sim;
    }

    private static (PlannerBot Bot, BotContext Context) Bot(Simulation sim, BotSettings? settings = null)
    {
        var context = new BotContext(sim, new RunRecorder() { Log = new List<string>() }, settings ?? new BotSettings(), new BotRandom(1));
        return (new PlannerBot(Goal.Parse("item:Iron:5"), context), context);
    }

    private static void Play(PlannerBot bot, BotContext context, double seconds)
    {
        double end = context.Time + seconds;
        while (context.Time < end)
        {
            context.ActionsLeft = context.Settings.ActionsPerThink;
            bot.Think(context);
            for (int i = 0; i < 30; i++)
            {
                context.Sim.Step(BotRun.StepSeconds);
            }
            context.Time += 1;
        }
    }

    private static int Count(Simulation sim, BuildingType type)
    {
        return sim.Buildings.Count(b => b.Type == type);
    }

    /// <summary>Three idle Steel Mills (15 Power each): 45 against the generator's 35, so one has to go.</summary>
    private static Building[] Mills(Simulation sim)
    {
        return Enumerable.Range(0, 3).Select(i => sim.Debug.PlaceBuilding(BuildingType.Smelter, 42 + i * 8, 30, Facing.South, level: 2)).ToArray();
    }

    [Fact]
    public void IdleLoadIsShedLabFirstUntilPowerIsNormal()
    {
        Simulation sim = Base();
        sim.Debug.SeedStockpile(ResourceType.Wood, 200f);
        Building[] mills = Mills(sim);
        Building lab = sim.Debug.PlaceBuilding(BuildingType.ResearchLab, 66, 30, Facing.South);
        (PlannerBot bot, BotContext context) = Bot(sim);

        Play(bot, context, 2);
        Assert.False(lab.Enabled);
        Assert.All(mills, m => Assert.True(m.Enabled));

        Play(bot, context, 60);
        Assert.Equal(1, mills.Count(m => !m.Enabled));
        Assert.Equal(CapacityState.Normal, sim.Capacity(CapacityType.Power).State);
        Assert.Equal(1, Count(sim, BuildingType.BurnerGenerator));
    }

    [Fact]
    public void ShedLoadComesBackWhenNeededAndPowerAllows()
    {
        Simulation sim = Base();
        sim.Debug.SeedStockpile(ResourceType.Wood, 200f);
        Building[] mills = Mills(sim);
        (PlannerBot bot, BotContext context) = Bot(sim);
        Play(bot, context, 10);
        Building shed = mills.Single(m => !m.Enabled);

        // A second generator gives room, and taking the Iron makes Iron wanted again.
        sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, GeneratorX, GeneratorZ + 8, Facing.South);
        sim.Debug.SeedStockpile(ResourceType.Iron, -5f);
        sim.Debug.SeedStockpile(ResourceType.IronOre, 20f);
        Play(bot, context, 30);

        Assert.True(shed.Enabled, StorageTests.Dump(context));
    }

    [Fact]
    public void AGeneratorOutOfFuelGetsFuelNotASecondGenerator()
    {
        Simulation sim = Base();
        sim.Debug.SeedStockpile(ResourceType.Stone, 100f);
        sim.Debug.SeedStockpile(ResourceType.Iron, 60f);
        sim.Debug.PlaceField(ResourceType.Coal, 16, 8);
        Building coalMine = sim.Debug.PlaceBuilding(BuildingType.Mine, 60, 36, Facing.South);
        sim.Debug.FillBuffer(coalMine.AnchorX, coalMine.AnchorZ, ResourceType.Coal, 20f);
        sim.Debug.PlaceBuilding(BuildingType.ResearchLab, 42, 30, Facing.South);
        (PlannerBot bot, BotContext context) = Bot(sim);

        Play(bot, context, 120);

        Assert.True(sim.Stockpile.GetValueOrDefault(ResourceType.Coal) > 0f || sim.Buildings.Any(b => b.Type == BuildingType.BurnerGenerator && sim.BuildingStatusOf(b).State == BuildingState.Working));
        Assert.Equal(1, Count(sim, BuildingType.BurnerGenerator));
    }

    [Fact]
    public void SheddingThreeTimesInTheWindowBuildsAGenerator()
    {
        Simulation sim = Base();
        sim.Debug.SeedStockpile(ResourceType.Wood, 200f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 100f);
        sim.Debug.SeedStockpile(ResourceType.Iron, 60f);
        for (int i = 0; i < 3; i++)
        {
            sim.Debug.PlaceBuilding(BuildingType.Smelter, 42 + i * 8, 30, Facing.South, level: 2);
        }
        sim.Debug.PlaceBuilding(BuildingType.Smelter, 66, 38, Facing.South, level: 2);
        sim.Debug.PlaceBuilding(BuildingType.Smelter, 58, 38, Facing.South, level: 2);
        sim.Debug.PlaceBuilding(BuildingType.ResearchLab, 66, 30, Facing.South);
        (PlannerBot bot, BotContext context) = Bot(sim);

        Play(bot, context, 300);

        Assert.True(2 == Count(sim, BuildingType.BurnerGenerator), StorageTests.Dump(context));
    }
}
