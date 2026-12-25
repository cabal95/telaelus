using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Tests;

/// <summary>Where the bot finds more Water once the ponds by its HQ are full: shores its network covers, then pump upgrades.</summary>
public class PumpTests
{
    private static void Play(Simulation sim, PlannerBot bot, BotContext context, double seconds, Func<bool> until)
    {
        double end = context.Time + seconds;
        while (context.Time < end && !until())
        {
            context.Elapsed = 5;
            context.ActionsLeft = 5;
            bot.Think(context);
            for (int step = 0; step < 150; step++)
            {
                sim.Step(BotRun.StepSeconds);
            }
            context.Time += 5;
            context.Recorder.Now = context.Time;
        }
    }

    [Fact]
    public void World_48s_pumps_go_on_the_lake_shore_an_Outpost_covers()
    {
        // World 48, bot seed 2, where it stalled: its pumps fill the ponds by the HQ, and an Outpost
        // stands on a lake shore about 97 map cells out.
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed48-pumps-full.save");
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        // The run's clock where it ended.
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(2))
        {
            Time = 53057
        };
        recorder.Now = context.Time;
        var bot = new PlannerBot(Goal.Parse("launch"), context);
        Building hqBuilding = sim.Buildings.First(b => b.Type == BuildingType.Hq);
        Vector3 hq = hqBuilding.Position;
        // Four Foresters by the HQ want 16 Water more than the pumps give, more than switching idle
        // buildings off can cover: a Water shortfall.
        for (int i = 0; i < 4; i++)
        {
            (int X, int Z) free = Enumerable.Range(0, 80).SelectMany(dx => Enumerable.Range(0, 80).Select(dz => (X: hqBuilding.AnchorX - 40 + dx, Z: hqBuilding.AnchorZ - 40 + dz)))
                .OrderBy(c => Math.Abs(c.X - hqBuilding.AnchorX) + Math.Abs(c.Z - hqBuilding.AnchorZ))
                .First(c => sim.CanPlace(BuildingType.Forester, c.X, c.Z, Facing.South));
            sim.Debug.PlaceBuilding(BuildingType.Forester, free.X, free.Z, Facing.South);
        }
        sim.Debug.SeedStockpile(ResourceType.Wood, 200f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 200f);
        int before = sim.Buildings.Max(b => b.Id);

        Play(sim, bot, context, 600, () => sim.Buildings.Any(b => b.Id > before && b.Type == BuildingType.WaterPump));

        Building pump = Assert.Single(sim.Buildings, b => b.Id > before && b.Type == BuildingType.WaterPump);
        Assert.True(pump.Position.DistanceTo(hq) > 160f, $"the new pump stands {pump.Position.DistanceTo(hq):0} units from the HQ");
    }

    /// <summary>
    /// The empty map at Tier 2 with the network's reach-out research done: one pond (map cell 16,16) with Mud all round but for one Water
    /// Pump's footprint south of it, so no second pump fits; three Foresters want 12 Water against
    /// the pump's 4; a Burner Generator for a Pumping Station's Power; a stocked HQ.
    /// </summary>
    private static (Simulation Sim, PlannerBot Bot, BotContext Context, RunRecorder Recorder) PondFull(bool poweredPumping, bool steel = true)
    {
        var sim = new Simulation(WorldSettings.Empty);
        // The network's reach-out projects done too, so only Water asks for research.
        IEnumerable<ResearchProject> done = ResearchDefs.All.Where(p => ResearchDefs.For(p).Unlocks is 2)
            .Append(ResearchProject.MaterialTransfer)
            .Append(ResearchProject.AdvancedMaterialTransfer)
            .Append(ResearchProject.Outposts);
        if (poweredPumping)
        {
            done = done.Append(ResearchProject.PoweredPumping);
        }
        foreach (ResearchProject project in done)
        {
            sim.Debug.SetResearchProgress(project, ResearchDefs.For(project).Work);
        }
        for (int x = 13; x <= 19; x++)
        {
            for (int z = 13; z <= 19; z++)
            {
                bool pumpCells = x is >= 15 and <= 17 && z is 17 or 18;
                if (!pumpCells)
                {
                    sim.Debug.SetTerrain(x, z, TerrainType.Mud);
                }
            }
        }
        sim.Debug.SetTerrain(16, 16, TerrainType.ShallowWater);
        sim.Debug.PlaceBuilding(BuildingType.WaterPump, 63, 68, Facing.North);
        Building hq = sim.Buildings.First(b => b.Type == BuildingType.Hq);
        for (int i = 0; i < 3; i++)
        {
            (int X, int Z) free = Enumerable.Range(0, 96).SelectMany(x => Enumerable.Range(0, 96).Select(z => (X: x, Z: z)))
                .OrderBy(c => Math.Abs(c.X - hq.AnchorX) + Math.Abs(c.Z - hq.AnchorZ))
                .First(c => sim.CanPlace(BuildingType.Forester, c.X, c.Z, Facing.South));
            sim.Debug.PlaceBuilding(BuildingType.Forester, free.X, free.Z, Facing.South);
        }
        Building generator = sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 44, 20, Facing.South);
        sim.Debug.FillBuffer(generator.AnchorX, generator.AnchorZ, ResourceType.Wood, 40f);
        foreach (ResourceType type in new[] { ResourceType.Wood, ResourceType.Stone, ResourceType.Iron, ResourceType.Steel, ResourceType.Concrete, ResourceType.Copper })
        {
            if (steel || type != ResourceType.Steel)
            {
                sim.Debug.SeedStockpile(type, 400f);
            }
        }
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        // One shed at most: the idle Foresters would otherwise be switched off down to the one that
        // matches the pump's 4.
        var settings = new BotSettings()
        {
            ShedLimit = 1
        };
        var context = new BotContext(sim, recorder, settings, new BotRandom(1));
        return (sim, new PlannerBot(Goal.Parse("item:Wood:5000"), context), context, recorder);
    }

    [Fact]
    public void With_no_spot_for_a_pump_the_bot_upgrades_one_to_a_Pumping_Station()
    {
        (Simulation sim, PlannerBot bot, BotContext context, RunRecorder recorder) = PondFull(poweredPumping: true);

        Play(sim, bot, context, 600, () => sim.Buildings.Any(b => b.Type == BuildingType.WaterPump && b.Level == 2));

        Assert.Contains(recorder.Log!, line => line.Contains("upgrade Water Pump to Pumping Station"));
        Assert.DoesNotContain(recorder.Log!, line => line.Contains("place Water Pump"));
    }

    [Fact]
    public void With_no_spot_for_a_pump_the_bot_researches_Powered_Pumping()
    {
        (Simulation sim, PlannerBot bot, BotContext context, RunRecorder recorder) = PondFull(poweredPumping: false);

        Play(sim, bot, context, 600, () => sim.ActiveResearch == ResearchProject.PoweredPumping);

        Assert.Equal(ResearchProject.PoweredPumping, sim.ActiveResearch);
    }

    [Fact]
    public void With_no_spot_for_a_pump_and_no_Steel_the_bot_works_toward_Powered_Pumping()
    {
        // Powered Pumping's fee takes Steel, none in stock and Steelmaking not researched: it cannot
        // start, so the bot works toward it (Steel wants a Steel Mill, which wants Steelmaking)
        // rather than explore for water that is not there, as in 48-3.
        (Simulation sim, PlannerBot bot, BotContext context, RunRecorder recorder) = PondFull(poweredPumping: false, steel: false);
        Assert.False(sim.CanStartResearch(ResearchProject.PoweredPumping));

        Play(sim, bot, context, 600, () => sim.ActiveResearch == ResearchProject.Steelmaking);

        Assert.Equal(ResearchProject.Steelmaking, sim.ActiveResearch);
    }
}
