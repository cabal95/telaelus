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
    public void A_shed_Deep_Mine_comes_back_into_the_free_supply_without_Iron_for_a_generator()
    {
        var sim = new Simulation(WorldSettings.Empty);
        foreach (ResearchProject project in ResearchDefs.All.Where(p => ResearchDefs.For(p).Unlocks is 2).Append(ResearchProject.DeepMining))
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
        (int X, int Z) deepSpot = Enumerable.Range(50, 46).SelectMany(x => Enumerable.Range(0, 40).Select(z => (X: x, Z: z)))
            .OrderBy(c => Math.Abs(c.X - 72) + Math.Abs(c.Z - 22))
            .First(c => sim.CanPlace(BuildingType.Mine, c.X, c.Z, Facing.South) && sim.WouldBeOnline(BuildingType.Mine, c.X, c.Z, Facing.South));
        Building deep = sim.Debug.PlaceBuilding(BuildingType.Mine, deepSpot.X, deepSpot.Z, Facing.South, level: 2);
        var generators = new List<Building>();
        for (int i = 0; i < 2; i++)
        {
            (int x, int z) = Free(sim, BuildingType.BurnerGenerator);
            Building generator = sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, x, z, Facing.South);
            sim.Debug.FillBuffer(generator.AnchorX, generator.AnchorZ, ResourceType.Coal, 50f);
            generators.Add(generator);
        }
        // A Steel Mill (15) and four Rock Crushers (5 each) besides the Deep Mine (20): 55 Power.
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
        // A generator gone: a Power shortfall, in which the idle Deep Mine is switched off.
        sim.Debug.RemoveBuilding(generators[1].AnchorX, generators[1].AnchorZ);
        Play(sim, bot, context, recorder, 120);
        // As in 26-2: Iron Ore runs out with the Deep Mine off, its 20 Power fits what is free (35
        // supplied, 15 drawn by the Steel Mill) but not the headroom, and a generator's 40 Iron is not in stock.
        foreach (Building crusher in sim.Buildings.Where(b => b.Type == BuildingType.RockCrusher).ToList())
        {
            sim.Debug.RemoveBuilding(crusher.AnchorX, crusher.AnchorZ);
        }
        foreach (ResourceType type in new[] { ResourceType.IronOre, ResourceType.Iron })
        {
            sim.Debug.SeedStockpile(type, -(sim.Stockpile.TryGetValue(type, out float held) ? held : 0f));
        }
        Play(sim, bot, context, recorder, 600);
        Assert.Contains(recorder.Log!, line => line.Contains("switch off Deep Mine"));
        Assert.True(sim.BuildingById(deep.Id)!.Enabled);
        Assert.DoesNotContain(recorder.Log!, line => line.Contains("place Burner Generator"));
    }

    [Fact]
    public void A_needed_building_with_no_Water_holds_up_none_behind_it()
    {
        (Simulation sim, PlannerBot bot, BotContext context, Building electrolyzer, Building refinery) = BothSwitchedOff();
        // A growing Forester, which is not idle, leaves 4 of the 8 Water: enough for the Refinery only.
        Building forester = Place(sim, BuildingType.Forester);
        Empty(sim, ResourceType.Hydrogen);
        Empty(sim, ResourceType.Kerosene);

        Play(sim, bot, context, context.Recorder, 60);

        Assert.True(refinery.Enabled);
        Assert.False(electrolyzer.Enabled);
        Assert.True(forester.Enabled);
    }

    [Fact]
    public void An_idle_machine_goes_off_to_give_a_needed_building_its_Water()
    {
        (Simulation sim, PlannerBot bot, BotContext context, Building electrolyzer, Building refinery) = BothSwitchedOff();
        // Two idle Chemical Plants, whose products nothing needs, leave 4 of the 8 Water.
        Place(sim, BuildingType.ChemicalPlant);
        Place(sim, BuildingType.ChemicalPlant);
        Empty(sim, ResourceType.Hydrogen);

        Play(sim, bot, context, context.Recorder, 60);

        Assert.True(electrolyzer.Enabled);
        Assert.False(refinery.Enabled);
        Assert.Single(sim.Buildings, b => b.Type == BuildingType.ChemicalPlant && !b.Enabled);
    }

    /// <summary>
    /// A base with everything a Rocket Fuel goal builds and two Water Pumps (8 Water) at a pond with
    /// no room for a third. In a Power shortfall, over by now, the bot switched off the Electrolyzer
    /// (6 Water) and then the Refinery (2), idle with Hydrogen and Kerosene in stock.
    /// </summary>
    private static (Simulation Sim, PlannerBot Bot, BotContext Context, Building Electrolyzer, Building Refinery) BothSwitchedOff()
    {
        var sim = new Simulation(WorldSettings.Empty);
        foreach (ResearchProject project in ResearchDefs.All)
        {
            sim.Debug.SetResearchProgress(project, ResearchDefs.For(project).Work);
        }
        for (int x = 13; x <= 19; x++)
        {
            for (int z = 12; z <= 20; z++)
            {
                if (x is < 15 or > 17 || z == 16)
                {
                    sim.Debug.SetTerrain(x, z, TerrainType.Mud);
                }
            }
        }
        sim.Debug.SetTerrain(16, 16, TerrainType.ShallowWater);
        sim.Debug.PlaceBuilding(BuildingType.WaterPump, 63, 68, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.WaterPump, 63, 58, Facing.South);
        foreach (BuildingType type in new[] { BuildingType.Mine, BuildingType.SandPit, BuildingType.LumberCamp, BuildingType.Smelter, BuildingType.Warehouse,
            BuildingType.Glassworks, BuildingType.ResearchLab, BuildingType.OilWell, BuildingType.TankFarm, BuildingType.TankFarm, BuildingType.FuelPlant, BuildingType.FuelPlant })
        {
            Place(sim, type);
        }
        Place(sim, BuildingType.Smelter, level: 2);
        Building electrolyzer = Place(sim, BuildingType.Electrolyzer);
        Building refinery = Place(sim, BuildingType.Refinery);
        List<Building> generators = Enumerable.Range(0, 4).Select(_ => PlaceGenerator(sim)).ToList();
        foreach (ResourceType type in new[] { ResourceType.Hydrogen, ResourceType.Kerosene, ResourceType.CrudeOil, ResourceType.Wood, ResourceType.Stone,
            ResourceType.Iron, ResourceType.Copper, ResourceType.Steel, ResourceType.Coal })
        {
            sim.Debug.SeedStockpile(type, 300f);
        }
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        // The idle Research Lab and Steel Mill go off first.
        var settings = new BotSettings()
        {
            ShedLimit = 4
        };
        var context = new BotContext(sim, recorder, settings, new BotRandom(1));
        var bot = new PlannerBot(Goal.Parse("item:RocketFuel:400"), context);
        Play(sim, bot, context, recorder, 15);
        foreach (Building generator in generators.Skip(1))
        {
            sim.Debug.RemoveBuilding(generator.AnchorX, generator.AnchorZ);
        }
        Play(sim, bot, context, recorder, 30);
        string log = string.Join("\n", recorder.Log!);
        int first = log.IndexOf("switch off Electrolyzer", StringComparison.Ordinal);
        int second = log.IndexOf("switch off Refinery", StringComparison.Ordinal);
        Assert.True(first >= 0 && second > first, log);
        for (int i = 0; i < 5; i++)
        {
            PlaceGenerator(sim);
        }
        return (sim, bot, context, electrolyzer, refinery);
    }

    private static void Empty(Simulation sim, ResourceType type)
    {
        sim.Debug.TakeFromStockpile(type, 1000f);
    }

    private static Building PlaceGenerator(Simulation sim)
    {
        Building generator = Place(sim, BuildingType.BurnerGenerator);
        sim.Debug.FillBuffer(generator.AnchorX, generator.AnchorZ, ResourceType.Coal, 50f);
        return generator;
    }

    private static Building Place(Simulation sim, BuildingType type, int level = 1)
    {
        (int x, int z) = Free(sim, type);
        return sim.Debug.PlaceBuilding(type, x, z, Facing.South, level: level);
    }
}
