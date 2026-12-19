using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Tests;

/// <summary>
/// Worlds whose HQ stands on the spawn region's own biome, with no clearing of Grassland and its
/// pond around it: world 12 has no water within the tier 1 network's reach, and world 6 is Tundra.
/// </summary>
public class NaturalSpawnTests
{
    private static (Simulation Sim, PlannerBot Bot, BotContext Context, RunRecorder Recorder) Load(string fixture, double time, int botSeed)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture);
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        // The settings a run on this bot seed draws, as the run that left the save did.
        var random = new BotRandom(botSeed);
        var context = new BotContext(sim, recorder, new BotSettings().Drawn(random), random)
        {
            Time = time
        };
        return (sim, new PlannerBot(Goal.Parse("launch"), context), context, recorder);
    }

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

    /// <summary>World 12, bot seed 1, at 1.5 h: the nearest water is an ocean shore 45 map cells from the HQ, beyond the pumps' widest search.</summary>
    [Fact]
    public void A_pump_with_no_water_near_the_hq_reaches_out_to_the_nearest_shore()
    {
        (Simulation sim, PlannerBot bot, BotContext context, RunRecorder recorder) = Load("seed12-far-water.save", 5402, 1);
        bool Pumped() => sim.Buildings.Any(b => b.Def.Name == "Water Pump");
        Assert.False(Pumped());

        // Without it, the first pump came at 19.4 h.
        Play(sim, bot, context, recorder, 2 * 3600, Pumped);

        Assert.True(Pumped(), string.Join("\n", recorder.Log!.TakeLast(20)));
    }

    /// <summary>
    /// World 6, bot seed 1, at 11 h: its Coal mines worked out, the next
    /// Coal field beyond the network, and the forests near the HQ cut out.
    /// </summary>
    [Fact]
    public void A_fuel_whose_fields_lie_beyond_the_network_falls_back_to_charcoal_from_grown_wood()
    {
        (Simulation sim, PlannerBot bot, BotContext context, RunRecorder recorder) = Load("seed6-coal-beyond.save", 39603, 1);
        bool FellBack() => recorder.Milestones.Any(m => m.Name == "Coal to Charcoal");

        // Without it, Wood alone for the burners to the end (a stall at 29.7 h), and no Charcoal Kiln.
        Play(sim, bot, context, recorder, 2 * 3600, FellBack);

        Assert.True(FellBack(), string.Join("\n", recorder.Log!.Where(l => !l.Contains(" hold ")).TakeLast(20)));
    }
}
