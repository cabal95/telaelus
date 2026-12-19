using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Tests;

/// <summary>The bot builds storage for what it wants now, such as a recipe input no step's cost holds.</summary>
public class StoreWantedTests
{
    [Fact]
    public void World_27s_Crude_Oil_gets_a_Tank_Farm()
    {
        // World 27, bot seed 7, where it stalled: its Oil Well is full, no Tank Farm stands, and the
        // Chemical Plant waits for Crude Oil, which has no storage without one.
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed27-no-tank-farm.save");
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        // The run's clock where it ended.
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(7))
        {
            Time = 76046
        };
        var bot = new PlannerBot(Goal.Parse("launch"), context);
        Assert.Equal(0f, sim.StorageLimit(ResourceType.CrudeOil));

        for (int think = 0; think < 120 && !recorder.Log!.Any(line => line.Contains("place Tank Farm")); think++)
        {
            recorder.Now = context.Time;
            context.Elapsed = 5;
            context.ActionsLeft = 5;
            bot.Think(context);
            for (int step = 0; step < 150; step++)
            {
                sim.Step(BotRun.StepSeconds);
            }
            context.Time += 5;
        }

        Assert.Contains(recorder.Log!, line => line.Contains("place Tank Farm") && line.Contains("(stores Crude Oil)"));
    }
}
