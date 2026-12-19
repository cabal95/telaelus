using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Tests;

/// <summary>Seed 2 at 30 hours (see <see cref="RelayRouteTests"/>): extractors beside far fields wait on the network reaching out.</summary>
public class ReachOutTests
{
    private static (Simulation Sim, PlannerBot Bot, BotContext Context) Loaded()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed2-oil-stranded.save");
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
        var context = new BotContext(sim, new RunRecorder() { Log = new List<string>() }, new BotSettings(), new BotRandom(1));
        return (sim, new PlannerBot(Goal.Parse("launch"), context), context);
    }

    private static int Searches(Simulation sim, PlannerBot bot, BotContext context, int thinks)
    {
        int before = bot.SpotSearches;
        for (int i = 0; i < thinks; i++)
        {
            context.ActionsLeft = 1;
            bot.Think(context);
            for (int step = 0; step < 30; step++)
            {
                sim.Step(BotRun.StepSeconds);
            }
            context.Time += 1;
        }
        return bot.SpotSearches - before;
    }

    [Fact]
    public void AReachOut_IsNotSearchedAgain_WhileTheNetworkStands()
    {
        (Simulation sim, PlannerBot bot, BotContext context) = Loaded();

        int first = Searches(sim, bot, context, 1);
        int next = Searches(sim, bot, context, 30);

        // Searching every think, as before the memo, makes 30 here.
        Assert.Equal(1, first);
        Assert.True(next <= 15, $"the next 30 thinks searched {next} times");
    }

    [Fact]
    public void AReachOut_IsSearchedAgain_OnceTheNetworkChanges()
    {
        (Simulation sim, PlannerBot bot, BotContext context) = Loaded();
        // The network changes now and then as the bot builds: wait for a think that searched nothing.
        int thinks = 0;
        while (Searches(sim, bot, context, 1) > 0 && thinks < 60)
        {
            thinks++;
        }
        Assert.True(thinks < 60, "no think went without a search");

        Building relay = sim.Buildings.Where(b => b.Def.IsRelay && b.Online).OrderBy(b => b.Id).First();
        Spot spot = Telaelus.Bots.Bot.Placement.Find(sim, new BotRandom(1), BuildingType.Relay, relay.Position, 30f, requireOnline: true)!.Value;
        sim.Debug.PlaceBuilding(BuildingType.Relay, spot.X, spot.Z, spot.Facing);
        int changed = Searches(sim, bot, context, 1);

        Assert.Equal(1, changed);
    }
}
