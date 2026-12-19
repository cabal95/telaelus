using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Tests;

/// <summary>Water for a building is not left waiting on a pump level whose research fee needs that building.</summary>
public class PumpUpgradeTests
{
    [Fact]
    public void World_33s_Electronics_Works_gets_Water_without_waiting_on_Advanced_Pumping()
    {
        // World 33, bot seed 4, where it stalled: the Electronics Works wants 2 Water with Water at 10
        // of 10 and no online spot for a pump, and Advanced Pumping's fee takes Electric Motors,
        // whose Copper Wire only an Electronics Works makes.
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed33-pump-research.save");
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
        Assert.False(sim.IsResearched(ResearchProject.AdvancedPumping));
        Assert.False(sim.CanStartResearch(ResearchProject.AdvancedPumping));
        Assert.DoesNotContain(sim.Buildings, b => b.Type == BuildingType.ElectronicsWorks);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(4))
        {
            Time = 86882.5
        };
        var bot = new PlannerBot(Goal.Parse("launch"), context);

        double end = context.Time + 1800;
        while (context.Time < end && !sim.Buildings.Any(b => b.Type == BuildingType.ElectronicsWorks))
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

        Assert.Contains(recorder.Log!, line => line.Contains("place Water Pump"));
        Assert.Contains(sim.Buildings, b => b.Type == BuildingType.ElectronicsWorks);
    }
}
