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
/// Glass wanted on the empty map with no Sand field: the bot makes Sand from Stone with the Rock
/// Crusher, then goes back to Sand fields once one turns up in reach.
/// </summary>
public class StopgapTests
{
    private static (Simulation Sim, PlannerBot Bot, BotContext Context) Base()
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.TeleportPlayer(44f, 14f);
        sim.Debug.PlaceField(ResourceType.Stone, 12, 1);
        sim.Debug.PlaceField(ResourceType.Wood, 12, 6);
        sim.Debug.PlaceBuilding(BuildingType.Mine, 53, 4, Facing.South);
        sim.Debug.SeedStockpile(ResourceType.Iron, 150f);
        sim.Debug.SeedStockpile(ResourceType.Lumber, 100f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 100f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 200f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 100f);
        var settings = new BotSettings()
        {
            FallbackSearchMinutes = 1
        };
        var context = new BotContext(sim, new RunRecorder() { Log = new List<string>() }, settings, new BotRandom(1));
        return (sim, new PlannerBot(Goal.Parse("item:Glass:5"), context), context);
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
    public void SandIsCrushedUntilASandFieldIsInReach()
    {
        (Simulation sim, PlannerBot bot, BotContext context) = Base();

        Play(bot, context, 120);
        Assert.Contains(ResourceType.Sand, bot.Preferences.Made);

        sim.Debug.PlaceField(ResourceType.Sand, 16, 1);
        Play(bot, context, 5);
        Assert.DoesNotContain(ResourceType.Sand, bot.Preferences.Made);
        Assert.Contains(context.Recorder.Milestones, m => m.Name == "Sand back to fields");
    }
}
