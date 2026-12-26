using System;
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

/// <summary>What a bot does with Wood once no forest is left in the network's reach.</summary>
public class WoodStallTests
{
    /// <summary>Plays the bot (a think every 5 s with 5 actions) until a condition holds after a think, or the time is up.</summary>
    private static bool Play(Simulation sim, PlannerBot bot, BotContext context, double seconds, Func<bool> until)
    {
        for (double end = context.Time + seconds; context.Time < end; context.Time += 5)
        {
            context.Recorder.Now = context.Time;
            context.Elapsed = 5;
            context.ActionsLeft = 5;
            bot.Think(context);
            if (until())
            {
                return true;
            }
            for (int step = 0; step < 150; step++)
            {
                sim.Step(BotRun.StepSeconds);
            }
        }
        return false;
    }

    /// <summary>A one-chunk map with the HQ in the middle and its only forest in a far corner, beyond the network.</summary>
    private static Simulation FarForest()
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.ResetToEmptyMap(size: 64);
        sim.Debug.PlaceBuilding(BuildingType.Hq, 128, 128, Facing.South);
        sim.Debug.PlaceField(ResourceType.Wood, 62, 62, 5000f);
        return sim;
    }

    [Fact]
    public void Burners_moved_onto_Coal_go_back_to_Best_when_the_Coal_runs_out()
    {
        // Short of the 10 Wood a Lumber Camp costs, so burners are moved onto Coal to spare it.
        Simulation sim = FarForest();
        for (int i = 0; i < 6; i++)
        {
            sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 122 + i * 6, 112, Facing.South);
        }
        sim.Debug.SeedStockpile(ResourceType.Wood, 4f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 90f);
        sim.Debug.SeedStockpile(ResourceType.Iron, 90f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 80f);
        var context = new BotContext(sim, new RunRecorder(), new BotSettings(), new BotRandom(1));
        var bot = new PlannerBot(Goal.Parse("item:Wood:90"), context);
        Assert.True(Play(sim, bot, context, 30, () => sim.Buildings.Any(b => b.FuelChoice == ResourceType.Coal)), "no burner moved onto Coal");

        sim.Debug.TakeFromStockpile(ResourceType.Coal, 1000f);

        Assert.True(Play(sim, bot, context, 60, () => sim.Buildings.All(b => b.FuelChoice is null)), "a burner is still set to Coal");
    }

    [Fact]
    public void With_Wood_to_spare_and_Stone_short_the_player_harvests_Stone()
    {
        // No Lumber Camp, 120 Wood of the 200 the HQ stores, and Stone wanted beyond what its Mine brings in.
        Simulation sim = FarForest();
        sim.Debug.PlaceField(ResourceType.Stone, 38, 32, 5000f);
        sim.Debug.PlaceBuilding(BuildingType.Mine, 157, 129, Facing.South);
        sim.Debug.SeedStockpile(ResourceType.Wood, 120f);
        var context = new BotContext(sim, new RunRecorder(), new BotSettings(), new BotRandom(1));
        var bot = new PlannerBot(Goal.Parse("item:Stone:90"), context);

        Play(sim, bot, context, 60, () => false);

        Assert.StartsWith("Harvest Stone", bot.Task);
        Assert.True(sim.Stockpile.GetValueOrDefault(ResourceType.Stone) > 0f, "no Stone came in");
    }
}
