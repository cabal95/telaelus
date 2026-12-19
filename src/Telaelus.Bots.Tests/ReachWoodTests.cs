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

/// <summary>While the bot saves Wood it seeks another Lumber Camp every think, not only once every consumer is off.</summary>
public class ReachWoodTests
{
    [Fact]
    public void Saving_Wood_seeks_a_Lumber_Camp_while_consumers_are_still_on()
    {
        // A Lumber Camp whose field is gone, five Burner Generators burning Wood, and a forest unworked.
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.PlaceField(ResourceType.Wood, 14, 14, 5000f);
        sim.Debug.PlaceBuilding(BuildingType.LumberCamp, 4, 52, Facing.South);
        for (int i = 0; i < 5; i++)
        {
            Building generator = sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 44 + i * 6, 20, Facing.South);
            sim.Debug.FillBuffer(generator.AnchorX, generator.AnchorZ, ResourceType.Wood, 5f);
        }
        // Under a Lumber Camp's 10 Wood: saving starts at once, with no extractor working.
        sim.Debug.SeedStockpile(ResourceType.Wood, 4f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 100f);
        sim.Debug.SeedStockpile(ResourceType.Iron, 100f);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(1));
        var bot = new PlannerBot(Goal.Parse("item:Wood:5000"), context);
        context.Elapsed = 5;
        context.ActionsLeft = 5;
        bot.Think(context);
        Assert.Contains(recorder.Log!, line => line.Contains("(saving Wood)"));
        // Enough for a camp, still far under half the storage, so saving goes on.
        sim.Debug.SeedStockpile(ResourceType.Wood, 24f);
        recorder.Log!.Clear();
        context.Time = 5;
        context.ActionsLeft = 5;
        bot.Think(context);

        Assert.Contains(recorder.Log!, line => line.Contains("switch off") && line.Contains("(saving Wood)"));
        Assert.Contains(recorder.Log!, line => line.Contains("place Lumber Camp") && line.Contains("(more Wood)"));
        Assert.True(sim.Buildings.Count(b => b.Type == BuildingType.BurnerGenerator && b.Enabled) >= 1, "a consumer is still on");
    }
}
