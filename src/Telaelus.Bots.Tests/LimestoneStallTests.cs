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

/// <summary>
/// World 34, bot seed 4, with fields at a third, where it stalled: every Limestone, Iron Ore, and
/// Coal field the network reached was worked out, and the Outpost that would reach the next ones
/// costs 60 Steel. The player hand-harvested Coal for the Steel, and the burners on Best burned it
/// as it came in, with Wood in storage.
/// </summary>
public class LimestoneStallTests
{
    private static void Play(Simulation sim, PlannerBot bot, BotContext context, RunRecorder recorder, double seconds, Func<bool>? until = null)
    {
        double end = context.Time + seconds;
        while (context.Time < end && until?.Invoke() != true)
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

    private static (Simulation Sim, PlannerBot Bot, BotContext Context, RunRecorder Recorder) Stalled()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed34-limestone-stall.save");
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(4))
        {
            Time = 68121
        };
        return (sim, new PlannerBot(Goal.Parse("launch"), context), context, recorder);
    }

    [Fact]
    public void Coal_wanted_with_no_Mine_working_moves_the_burners_onto_Wood()
    {
        (Simulation sim, PlannerBot bot, BotContext context, RunRecorder recorder) = Stalled();
        Assert.All(sim.Buildings.Where(b => b.Def.BurnsFuel), b => Assert.Null(b.FuelChoice));

        // Three thinks: upkeep runs before demand, so the first knows of no want of Coal yet; then one burner a think.
        Play(sim, bot, context, recorder, 15);

        string[] moved = recorder.Log!.Where(line => line.Contains(" burn ")).Select(line => line[9..]).ToArray();
        Assert.Equal(new[]
        {
            "burn Wood at Burner Generator #8 (sparing Coal)",
            "burn Wood at Burner Generator #29 (sparing Coal)"
        }, moved);
        Assert.Equal(ResourceType.Wood, sim.BuildingById(8)!.FuelChoice);
    }

    [Fact]
    public void A_moved_burner_goes_back_to_Best_once_the_Wood_runs_low()
    {
        (Simulation sim, PlannerBot bot, BotContext context, RunRecorder recorder) = Stalled();
        Play(sim, bot, context, recorder, 10);
        Assert.Equal(ResourceType.Wood, sim.BuildingById(8)!.FuelChoice);

        // Down to what a Lumber Camp costs: what is held for Wood.
        sim.Debug.SeedStockpile(ResourceType.Wood, 5f - sim.Stockpile[ResourceType.Wood]);
        Play(sim, bot, context, recorder, 5);

        Assert.Contains(recorder.Log!, line => line.EndsWith("burn Best at Burner Generator #8 (done sparing Coal)"));
        Assert.Null(sim.BuildingById(8)!.FuelChoice);
    }
}
