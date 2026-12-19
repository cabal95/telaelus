using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

/// <summary>A building the bot switched off in a shortfall comes back once needed and its draw fits the free supply.</summary>
public class SwitchBackTests
{
    private static void Play(Simulation sim, PlannerBot bot, BotContext context, RunRecorder recorder, double seconds)
    {
        double end = context.Time + seconds;
        while (context.Time < end)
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

    private static (int X, int Z) Free(Simulation sim, BuildingType type)
    {
        Building hq = sim.Buildings.First(b => b.Type == BuildingType.Hq);
        return Enumerable.Range(0, 96).SelectMany(x => Enumerable.Range(0, 96).Select(z => (X: x, Z: z)))
            .OrderBy(c => Math.Abs(c.X - hq.AnchorX) + Math.Abs(c.Z - hq.AnchorZ))
            .First(c => sim.CanPlace(type, c.X, c.Z, Facing.South) && sim.WouldBeOnline(type, c.X, c.Z, Facing.South));
    }

    [Fact]
    public void A_shed_Drill_Rig_comes_back_into_the_free_supply_without_Iron_for_a_generator()
    {
        var sim = new Simulation(WorldSettings.Empty);
        foreach (ResearchProject project in ResearchDefs.All.Where(p => ResearchDefs.For(p).Unlocks is 2).Append(ResearchProject.PoweredMining))
        {
            sim.Debug.SetResearchProgress(project, ResearchDefs.For(project).Work);
        }
        sim.Debug.PlaceField(ResourceType.IronOre, 18, 4, 5000f);
        // A working Lumber Camp, so Wood is never saved (switching the generators off).
        sim.Debug.PlaceField(ResourceType.Wood, 14, 2, 5000f);
        (int X, int Z) campSpot = Enumerable.Range(40, 56).SelectMany(x => Enumerable.Range(0, 40).Select(z => (X: x, Z: z)))
            .OrderBy(c => Math.Abs(c.X - 58) + Math.Abs(c.Z - 10))
            .First(c => sim.CanPlace(BuildingType.LumberCamp, c.X, c.Z, Facing.South) && sim.WouldBeOnline(BuildingType.LumberCamp, c.X, c.Z, Facing.South));
        sim.Debug.PlaceBuilding(BuildingType.LumberCamp, campSpot.X, campSpot.Z, Facing.South);
        (int X, int Z) rigSpot = Enumerable.Range(50, 46).SelectMany(x => Enumerable.Range(0, 40).Select(z => (X: x, Z: z)))
            .OrderBy(c => Math.Abs(c.X - 72) + Math.Abs(c.Z - 22))
            .First(c => sim.CanPlace(BuildingType.Mine, c.X, c.Z, Facing.South) && sim.WouldBeOnline(BuildingType.Mine, c.X, c.Z, Facing.South));
        Building rig = sim.Debug.PlaceBuilding(BuildingType.Mine, rigSpot.X, rigSpot.Z, Facing.South, level: 2);
        var generators = new List<Building>();
        for (int i = 0; i < 2; i++)
        {
            (int x, int z) = Free(sim, BuildingType.BurnerGenerator);
            Building generator = sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, x, z, Facing.South);
            sim.Debug.FillBuffer(generator.AnchorX, generator.AnchorZ, ResourceType.Coal, 50f);
            generators.Add(generator);
        }
        // A Steel Mill (15) and four Rock Crushers (5 each) besides the Drill Rig (10): 45 Power.
        foreach (BuildingType type in new[] { BuildingType.Smelter, BuildingType.RockCrusher, BuildingType.RockCrusher, BuildingType.RockCrusher, BuildingType.RockCrusher })
        {
            (int x, int z) = Free(sim, type);
            sim.Debug.PlaceBuilding(type, x, z, Facing.South, level: type == BuildingType.Smelter ? 2 : 1);
        }
        sim.Debug.SeedStockpile(ResourceType.Coal, 60f);
        sim.Debug.SeedStockpile(ResourceType.IronOre, 60f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 300f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 100f);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(1));
        var bot = new PlannerBot(Goal.Parse("item:Iron:400"), context);
        Play(sim, bot, context, recorder, 60);
        // A generator gone: a Power shortfall, in which the idle Drill Rig is switched off.
        sim.Debug.RemoveBuilding(generators[1].AnchorX, generators[1].AnchorZ);
        Play(sim, bot, context, recorder, 120);
        // As in 26-2: Iron Ore runs out with the Drill Rig off, its 10 Power fits what is free (35
        // supplied, 25 drawn by the Steel Mill, one Rock Crusher, and the Lumber Mill) but not the
        // headroom, and a generator's 40 Iron is not in stock.
        foreach (Building crusher in sim.Buildings.Where(b => b.Type == BuildingType.RockCrusher).Take(3).ToList())
        {
            sim.Debug.RemoveBuilding(crusher.AnchorX, crusher.AnchorZ);
        }
        Building camp = sim.Buildings.First(b => b.Type == BuildingType.LumberCamp);
        sim.Debug.RemoveBuilding(camp.AnchorX, camp.AnchorZ);
        sim.Debug.PlaceBuilding(BuildingType.LumberCamp, camp.AnchorX, camp.AnchorZ, Facing.South, level: 2);
        foreach (ResourceType type in new[] { ResourceType.IronOre, ResourceType.Iron })
        {
            sim.Debug.SeedStockpile(type, -(sim.Stockpile.TryGetValue(type, out float held) ? held : 0f));
        }
        Play(sim, bot, context, recorder, 600);
        Assert.Contains(recorder.Log!, line => line.Contains("switch off Drill Rig"));
        Assert.True(sim.BuildingById(rig.Id)!.Enabled);
        Assert.DoesNotContain(recorder.Log!, line => line.Contains("place Burner Generator"));
    }
}
