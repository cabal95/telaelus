using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Tests;

/// <summary>A kept field beyond the network gives way to one in reach, whatever the think times.</summary>
public class FieldChoiceTests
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

    [Fact]
    public void World_40s_Copper_Mine_goes_to_a_field_that_comes_in_reach()
    {
        // World 40, bot seed 3, where it stalled: no Copper Ore extractor stands, and reaching the
        // nearest field takes an Outpost's 60 Steel. The Outpost that puts four Copper fields in
        // reach is taken away for now, so the bot settles on one beyond the network.
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed40-copper-beyond.save");
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
        Building outpost = sim.BuildingById(41)!;
        Building relay = sim.BuildingById(42)!;
        Assert.Equal(BuildingType.Outpost, outpost.Type);
        Assert.Equal(BuildingType.Relay, relay.Type);
        var taken = new[] { outpost, relay }.Select(b => (b.Type, b.AnchorX, b.AnchorZ, b.Facing, b.Level)).ToList();
        sim.Debug.RemoveBuilding(outpost.AnchorX, outpost.AnchorZ);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        // Thinks whose whole seconds are never a multiple of 30, as a run's clock drifts to.
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(3))
        {
            Time = 44147.6
        };
        var bot = new PlannerBot(Goal.Parse("launch"), context);
        // A Mine placed for Copper Ore, or one placed for another deposit that works Copper Ore too.
        bool CopperMine() => recorder.Log!.Any(line => line.Contains("place Mine") && line.Contains("(works Copper Ore)"))
            || sim.Buildings.Any(b => b.Online && b.WorkedFields.ContainsKey(ResourceType.CopperOre));
        // Half a minute on, while Copper Ore is still wanted (the player harvests it by hand meanwhile).
        Play(sim, bot, context, recorder, 35);
        Assert.False(CopperMine());
        Assert.Equal("no spot for Mine (works Copper Ore)", bot.Blocker);

        // The Outpost back, with the Relay that links it (the bot demolishes a Relay that links no Outpost).
        foreach ((BuildingType type, int x, int z, Facing facing, int level) in taken)
        {
            if (!sim.Buildings.Any(b => b.Type == type && b.AnchorX == x && b.AnchorZ == z))
            {
                sim.Debug.PlaceBuilding(type, x, z, facing, level);
            }
        }
        Play(sim, bot, context, recorder, 600, CopperMine);

        Assert.True(CopperMine());
    }
}
