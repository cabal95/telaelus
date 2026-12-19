using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Tests;

/// <summary>A network expansion whose tier is still locked never stands in for an Outpost.</summary>
public class LockedExpansionTests
{
    [Fact]
    public void World_23s_Oil_Well_gets_an_Outpost_when_the_expansion_waits_on_its_tier()
    {
        // World 23, bot seed 6, where it stalled for 14 hours: the only Crude Oil in reach lies past
        // an Outpost whose three hub slots are taken. Network Expansion I (tier 3) would free a slot,
        // but tier 3 waits on Electronics, which waits on Plastic from this very Oil Well.
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed23-locked-expansion.save");
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
        Assert.True(ResearchDefs.For(ResearchProject.NetworkExpansion1).Tier > sim.UnlockedTier);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(6))
        {
            Time = 92440
        };
        var bot = new PlannerBot(Goal.Parse("launch"), context);
        bool Placed() => recorder.Log!.Any(line => line.Contains("place Oil Well"));

        double end = context.Time + 600;
        while (context.Time < end && !Placed())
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

        Assert.Contains(recorder.Log!, line => line.Contains("place Outpost"));
        Assert.True(Placed());
    }
}
