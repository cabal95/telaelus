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

/// <summary>
/// World 32, bot seed 5, at 11.5 h, before it stalled: the Deep Well the plan wants for Crude Oil has
/// no spot beside the Salt Dome motherlode, and every Coal field is beyond the network, so a Mine for
/// Coal reaches out earlier in each think. With the HQ's hub reach at 180, a live Crude Oil field
/// comes within a hub's reach, so the plan sources Crude Oil from an Oil Well there instead.
/// </summary>
public class DeepWellStallTests
{
    private static void Play(Simulation sim, PlannerBot bot, BotContext context, RunRecorder recorder, double seconds, Func<bool> until)
    {
        double end = context.Time + seconds;
        while (context.Time < end && !until())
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
    }

    [Fact]
    public void A_deep_site_with_no_spot_gives_way_to_the_next_while_another_build_reaches_out()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed32-deep-well-stall.save");
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(5))
        {
            Time = 41402
        };
        var bot = new PlannerBot(Goal.Parse("launch"), context);
        bool Placed() => sim.Buildings.Any(b => b.Type == BuildingType.OilWell);
        Assert.False(Placed());

        // Once, an hour of "no spot for Deep Well" beside the Salt Dome.
        Play(sim, bot, context, recorder, 3600, Placed);

        Assert.Contains(recorder.Log!, line => line.EndsWith("place Oil Well at 110,-98 (step Oil Well)"));
    }
}
