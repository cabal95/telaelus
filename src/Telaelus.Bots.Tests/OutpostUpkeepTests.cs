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
/// An Outpost in the empty map's far corner, linked home by one Relay, with no fields anywhere and
/// the goal's Iron already stored, so only the Outpost upkeep rules act.
/// </summary>
public class OutpostUpkeepTests
{
    private static (Simulation Sim, Building Outpost, Building Relay) Base()
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.TeleportPlayer(44f, 14f);
        sim.Debug.SeedStockpile(ResourceType.Iron, 5f);
        Building relay = sim.Debug.PlaceBuilding(BuildingType.Relay, 44, 40, Facing.South);
        Building outpost = sim.Debug.PlaceBuilding(BuildingType.Outpost, 4, 70, Facing.South);
        return (sim, outpost, relay);
    }

    private static (PlannerBot Bot, BotContext Context) Bot(Simulation sim)
    {
        var context = new BotContext(sim, new RunRecorder() { Log = new List<string>() }, new BotSettings(), new BotRandom(1));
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

    [Fact]
    public void AnOutpostWhoseLastBuildingWentComesDownWithItsRelay()
    {
        (Simulation sim, Building outpost, Building relay) = Base();
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, 4, 84, Facing.South);
        (PlannerBot bot, BotContext context) = Bot(sim);
        Play(bot, context, 5);
        Assert.True(sim.TryDestroyBuilding(smelter.Id));

        Play(bot, context, 250);
        Assert.NotNull(sim.BuildingById(outpost.Id));

        Play(bot, context, 70);
        Assert.Null(sim.BuildingById(outpost.Id));
        Assert.Null(sim.BuildingById(relay.Id));
        Assert.Equal(1, context.Recorder.Demolished["serves nothing"]);
        Assert.Equal(1, context.Recorder.Demolished["links no Outpost"]);
        Assert.Equal(1, context.Recorder.CommandsByType["demolish Outpost"]);
    }

    [Fact]
    public void ANewOutpostWaitsForWhatItWasPlacedFor()
    {
        (Simulation sim, Building outpost, Building relay) = Base();
        (PlannerBot bot, BotContext context) = Bot(sim);

        Play(bot, context, 400);
        Assert.NotNull(sim.BuildingById(outpost.Id));
        Assert.NotNull(sim.BuildingById(relay.Id));
    }

    [Fact]
    public void AnOutpostWithABuildingOnItsNetworkStays()
    {
        (Simulation sim, Building outpost, Building relay) = Base();
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, 4, 84, Facing.South);
        Assert.Same(outpost, smelter.Anchor);
        (PlannerBot bot, BotContext context) = Bot(sim);

        Play(bot, context, 400);
        Assert.NotNull(sim.BuildingById(outpost.Id));
        Assert.NotNull(sim.BuildingById(relay.Id));
    }
}
