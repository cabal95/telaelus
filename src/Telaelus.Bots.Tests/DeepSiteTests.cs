using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Planning;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

/// <summary>
/// The bot and the deep levels on the empty map (24 map cells, all explored, all where the network
/// reaches): when it builds a Deep Mine beside a site, which yield it gives, and the pre-check.
/// </summary>
public class DeepSiteTests
{
    /// <summary>The empty map at Tier 3 with Deep Mining done, a stocked HQ, and a field each of Wood and Stone.</summary>
    private static Simulation Tier3()
    {
        var sim = new Simulation(WorldSettings.Empty);
        foreach (ResearchProject project in ResearchDefs.All.Where(p => ResearchDefs.For(p).Unlocks is 2 or 3).Append(ResearchProject.DeepMining))
        {
            sim.Debug.SetResearchProgress(project, ResearchDefs.For(project).Work);
        }
        foreach (ResourceType type in new[] { ResourceType.Wood, ResourceType.Stone, ResourceType.Iron, ResourceType.Steel, ResourceType.Concrete, ResourceType.Copper })
        {
            sim.Debug.SeedStockpile(type, 400f);
        }
        sim.Debug.SeedStockpile(ResourceType.Coal, 300f);
        // A start's Wood and Stone, west of the HQ.
        sim.Debug.PlaceField(ResourceType.Wood, 2, 4, 5000f);
        sim.Debug.PlaceField(ResourceType.Stone, 2, 9, 5000f);
        return sim;
    }

    /// <summary>Plays the bot for a while (a think every 5 s with 5 actions), returning its recorder.</summary>
    private static RunRecorder Play(Simulation sim, string goal, double minutes, Func<double, bool>? until = null)
    {
        var recorder = new RunRecorder()
        {
            Log = new List<string>()
        };
        var context = new BotContext(sim, recorder, new BotSettings(), new BotRandom(1));
        var bot = new PlannerBot(Goal.Parse(goal), context);
        for (double time = 0; time < minutes * 60; time += 5)
        {
            context.Time = time;
            recorder.Now = time;
            context.Elapsed = 5;
            context.ActionsLeft = 5;
            bot.Think(context);
            for (int step = 0; step < 150; step++)
            {
                sim.Step(BotRun.StepSeconds);
            }
            if (until?.Invoke(time) == true)
            {
                break;
            }
        }
        return recorder;
    }

    private static IEnumerable<Building> DeepMines(Simulation sim)
    {
        return sim.Buildings.Where(b => b.Type == BuildingType.Mine && b.Level == 2);
    }

    [Fact]
    public void Need_A_little_from_a_site_at_hand_but_a_lot_from_an_Outpost_of_fields()
    {
        // The user's example: an Outpost bringing 4 Iron Ore fields in reach (a Mine, 8 s a
        // unit), against a Laterite motherlode the network reaches (Iron Ore every 5 s), Deep Mining done.
        double FieldHours(float need) => DeepEstimate.FieldHours(need, 8f, fields: 4, setupHours: 0.5);
        double DeepHours(float need) => DeepEstimate.DeepHours(need, 5f, researchHours: 0);

        Assert.True(DeepHours(100) < FieldHours(100), "a little Iron Ore comes from the motherlode at hand");
        Assert.True(FieldHours(2000) < DeepHours(2000), "a lot of Iron Ore comes from the Outpost's four fields");
        Assert.Equal(1.611, FieldHours(2000), 3);
        Assert.Equal(2.778, DeepHours(2000), 3);
    }

    [Fact]
    public void With_no_field_left_the_bot_builds_a_Deep_Mine_beside_the_worked_out_cell()
    {
        Simulation sim = Tier3();
        sim.Debug.SetWorkedOut(14, 6, ResourceType.IronOre);

        RunRecorder recorder = Play(sim, "item:Iron Ore:300", minutes: 40, _ => DeepMines(sim).Any());

        Building deep = Assert.Single(DeepMines(sim));
        Assert.Equal(((ResourceField?)null, (ResourceType?)ResourceType.IronOre), sim.DeepSiteAround(deep));
        Assert.Contains(recorder.Milestones, m => m.Name == "Iron Ore from the worked-out Iron Ore" && m.Detail == "must");
    }

    [Fact]
    public void With_no_field_at_all_the_bot_builds_a_Deep_Mine_beside_a_motherlode()
    {
        Simulation sim = Tier3();
        ResourceField laterite = sim.Debug.PlaceMotherlode(MotherlodeType.Laterite, 15, 14);

        RunRecorder recorder = Play(sim, "item:Iron Ore:300", minutes: 40, _ => DeepMines(sim).Any());

        Building deep = Assert.Single(DeepMines(sim));
        Assert.Same(laterite, sim.DeepSiteAround(deep)!.Value.Motherlode);
        Assert.Contains(recorder.Milestones, m => m.Name == "Iron Ore from the Laterite motherlode" && m.Detail == "must");
    }

    [Fact]
    public void A_Deep_Well_giving_the_Sulfur_wanted_is_switched_back_on_after_a_power_cut()
    {
        Simulation sim = Tier3();
        sim.Debug.SetResearchProgress(ResearchProject.DeepDrilling, ResearchDefs.For(ResearchProject.DeepDrilling).Work);
        ResourceField pit = sim.Debug.PlaceMotherlode(MotherlodeType.TarPit, 15, 14);
        sim.Debug.PlaceField(ResourceType.IronOre, 4, 14, 5000f);
        sim.Debug.PlaceField(ResourceType.Coal, 8, 17, 5000f);
        int x = (int)pit.MinX;
        int z = (int)pit.MinZ;
        Building well = sim.Debug.PlaceBuilding(BuildingType.OilWell, x - 6, z, Facing.South, level: 2);
        Assert.True(sim.SetOutputChoice(well.Id, ResourceType.Sulfur));
        // Full, and all that an Oil Well's own list of deposits holds.
        sim.Debug.SeedStockpile(ResourceType.CrudeOil, sim.StorageLimit(ResourceType.CrudeOil));

        bool wasOff = false;

        Play(sim, "item:Sulfur:20", minutes: 40, time =>
        {
            wasOff |= !well.Enabled;
            if (time == 60)
            {
                sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, x - 14, z, Facing.South);
            }
            return sim.Stockpile.GetValueOrDefault(ResourceType.Sulfur) >= 20f;
        });

        Assert.True(wasOff);
        Assert.InRange(sim.Stockpile.GetValueOrDefault(ResourceType.Sulfur), 20f, float.MaxValue);
    }

    [Fact]
    public void With_no_room_for_a_second_Deep_Well_the_one_on_the_pit_switches_to_the_Sulfur_wanted()
    {
        Simulation sim = Tier3();
        sim.Debug.SetResearchProgress(ResearchProject.DeepDrilling, ResearchDefs.For(ResearchProject.DeepDrilling).Work);
        ResourceField pit = sim.Debug.PlaceMotherlode(MotherlodeType.TarPit, 15, 14);
        sim.Debug.PlaceField(ResourceType.IronOre, 4, 14, 5000f);
        sim.Debug.PlaceField(ResourceType.Coal, 8, 17, 5000f);
        Building well = sim.Debug.PlaceBuilding(BuildingType.OilWell, (int)pit.MinX - 6, (int)pit.MinZ, Facing.South, level: 2);
        Assert.Equal(ResourceType.CrudeOil, sim.OutputOf(well));
        // Fields of Uranium Ore, which nothing here wants, fill the rest of the ring round the pit.
        for (int x = 14; x <= 17; x++)
        {
            for (int z = 13; z <= 16; z++)
            {
                bool onPit = x is 15 or 16 && z is 14 or 15;
                bool underWell = x == 14 && z is 14 or 15;
                if (!onPit && !underWell)
                {
                    sim.Debug.PlaceField(ResourceType.UraniumOre, x, z, 100f);
                }
            }
        }

        // Well inside the hour a well keeps its yield otherwise.
        Play(sim, "item:Sulfur:20", minutes: 45, _ => sim.OutputOf(well) == ResourceType.Sulfur);

        Assert.Equal(ResourceType.Sulfur, sim.OutputOf(well));
        Assert.Single(sim.Buildings, b => b.Type == BuildingType.OilWell);
    }

    [Fact]
    public void A_live_field_the_network_reaches_comes_before_a_motherlode()
    {
        Simulation sim = Tier3();
        sim.Debug.PlaceField(ResourceType.IronOre, 4, 14, 5000f);
        sim.Debug.PlaceMotherlode(MotherlodeType.Laterite, 15, 14);

        Play(sim, "item:Iron Ore:300", minutes: 10, _ => sim.Buildings.Any(b => b.Type == BuildingType.Mine));

        Assert.Empty(DeepMines(sim));
        Building mine = Assert.Single(sim.Buildings, b => b.Type == BuildingType.Mine);
        Assert.Equal(ResourceType.IronOre, Assert.IsType<ResourceField>(sim.FieldsInRange(mine.Position, mine.Def.WorkRadius, ResourceType.IronOre).FirstOrDefault()).Type);
    }

    [Fact]
    public void A_Deep_Mine_on_a_motherlode_switches_to_the_most_needed_yield_only_after_an_hour()
    {
        Simulation sim = Tier3();
        ResourceField laterite = sim.Debug.PlaceMotherlode(MotherlodeType.Laterite, 15, 14);
        // Beside the motherlode's west edge, yielding Iron Ore (its largest share) as placed.
        Building deep = sim.Debug.PlaceBuilding(BuildingType.Mine, (int)laterite.MinX - 6, (int)laterite.MinZ, Facing.South, level: 2);
        Assert.Equal(ResourceType.IronOre, sim.OutputOf(deep));

        ResourceType? before = null;
        RunRecorder recorder = Play(sim, "item:Bauxite:2000", minutes: 62, time =>
        {
            if (time < 59 * 60)
            {
                before = sim.OutputOf(deep);
            }
            return false;
        });

        Assert.Equal(ResourceType.IronOre, before);
        Assert.Equal(ResourceType.Bauxite, sim.OutputOf(deep));
        Assert.Single(recorder.Log!, line => line.Contains($"#{deep.Id} to Bauxite"));
    }

    [Fact]
    public void A_Mine_whose_field_ran_out_beside_its_worked_out_cell_is_upgraded_not_demolished()
    {
        Simulation sim = Tier3();
        // A Mine bordering map cell (14, 6), whose Iron Ore is worked out; no live field in its radius.
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 14 * 4 - 6, 6 * 4, Facing.South);
        sim.Debug.SetWorkedOut(14, 6, ResourceType.IronOre);

        RunRecorder recorder = Play(sim, "item:Iron Ore:300", minutes: 20, _ => sim.BuildingById(mine.Id) is not { Level: < 2 });

        Building upgraded = Assert.IsType<Building>(sim.BuildingById(mine.Id));
        Assert.Equal(2, upgraded.Level);
        Assert.DoesNotContain(recorder.Log!, line => line.Contains("demolish"));
    }

    [Fact]
    public void The_pre_check_counts_a_motherlode_in_reach_as_unlimited_once_Deep_Mining_is_reachable()
    {
        Goal goal = Goal.Parse("building:Mine:2");
        BillOfMaterials bill = BillOfMaterials.For(goal);
        Assert.Contains(bill.Raw, r => r.Resource == ResourceType.Coal);
        Simulation World(bool motherlode)
        {
            var sim = new Simulation(WorldSettings.Empty);
            int cell = 0;
            foreach (BomRaw raw in bill.Raw)
            {
                // Plenty of everything the goal takes in its own field, Coal only just enough.
                sim.Debug.PlaceField(raw.Resource, 2 + cell % 5 * 4, 2 + cell / 5 * 4, raw.Resource == ResourceType.Coal ? (float)Math.Ceiling(raw.Total) : 100000f);
                cell++;
            }
            if (motherlode)
            {
                sim.Debug.PlaceMotherlode(MotherlodeType.CoalMeasures, 20, 20);
            }
            return sim;
        }

        PreCheckLine without = PreCheck.Of(goal, () => World(false), 320, InputPreferences.None).Lines.Single(l => l.Resource == "Coal");
        PreCheckLine with = PreCheck.Of(goal, () => World(true), 320, InputPreferences.None).Lines.Single(l => l.Resource == "Coal");

        Assert.False(without.Unlimited);
        Assert.True(with.Unlimited);
        Assert.False(with.Short);
    }
}
