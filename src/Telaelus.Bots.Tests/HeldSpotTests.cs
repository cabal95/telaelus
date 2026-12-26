using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;

namespace Telaelus.Bots.Tests;

/// <summary>A spot found with no action left is kept until it can be placed, and pumps look beside known water.</summary>
public class HeldSpotTests
{
    /// <summary>The searches the network makes for its own hubs, Outposts, and Relays, which hand on a fixed spot and are not held.</summary>
    private static readonly HashSet<string> NetworkPurposes = new()
    {
        "reaches the network out",
        "anchors the network far out",
        "links an Outpost",
        "links an Outpost on the route",
        "river check"
    };

    private static (Simulation Sim, PlannerBot Bot, BotContext Context) Loaded()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "seed2-oil-stranded.save");
        Simulation sim = Simulation.FromSave(SaveFormat.Read(File.ReadAllBytes(path)).Sim);
        var context = new BotContext(sim, new RunRecorder() { Log = new List<string>() }, new BotSettings(), new BotRandom(1));
        return (sim, new PlannerBot(Goal.Parse("launch"), context), context);
    }

    /// <summary>World 13 with Wood and Stone in sight of its spawn, its HQ stocked so that its first buildings wait on nothing but an action.</summary>
    private static (Simulation Sim, PlannerBot Bot, BotContext Context) Stocked()
    {
        var sim = new Simulation(WorldSettings.Generated(13));
        foreach (ResourceType type in new[] { ResourceType.Wood, ResourceType.Stone, ResourceType.Iron, ResourceType.Copper })
        {
            sim.Debug.SeedStockpile(type, 500f);
        }
        (int x, int z) = sim.Generator!.SpawnCell;
        sim.Debug.PlaceField(ResourceType.Wood, x + 5, z, 350f);
        sim.Debug.PlaceField(ResourceType.Stone, x, z + 5, 350f);
        var context = new BotContext(sim, new RunRecorder() { Log = new List<string>() }, new BotSettings(), new BotRandom(1));
        return (sim, new PlannerBot(Goal.Parse("launch"), context), context);
    }

    /// <summary>Building searches that found a spot, by building and purpose, after one think with the given actions.</summary>
    private static Dictionary<(string, string), int> FoundAfterThink(Simulation sim, PlannerBot bot, BotContext context, int actions)
    {
        Dictionary<(string, string), int> before = Found(bot);
        context.ActionsLeft = actions;
        bot.Think(context);
        for (int step = 0; step < 30; step++)
        {
            sim.Step(BotRun.StepSeconds);
        }
        context.Time += 1;
        return Found(bot)
            .Select(pair => (pair.Key, pair.Value - before.GetValueOrDefault(pair.Key)))
            .Where(pair => pair.Item2 > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Item2);
    }

    private static Dictionary<(string, string), int> Found(PlannerBot bot)
    {
        return bot.Searches.Rows()
            .Where(row => row.Outcome == "found online" && !NetworkPurposes.Contains(row.Purpose))
            .GroupBy(row => (row.Building, row.Purpose))
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Count));
    }

    [Fact]
    public void ASpotFoundWithNoActionLeft_IsNotSearchedForAgain()
    {
        (Simulation sim, PlannerBot bot, BotContext context) = Stocked();

        Dictionary<(string, string), int> first = FoundAfterThink(sim, bot, context, actions: 0);
        Dictionary<(string, string), int> second = FoundAfterThink(sim, bot, context, actions: 0);

        Assert.NotEmpty(first);
        Assert.Empty(second.Keys.Intersect(first.Keys));
    }

    [Fact]
    public void AHeldSpot_IsPlaced_OnceAnActionIsLeft()
    {
        (Simulation sim, PlannerBot bot, BotContext context) = Stocked();
        Dictionary<(string, string), int> held = FoundAfterThink(sim, bot, context, actions: 0);
        int buildings = sim.Buildings.Count;

        Dictionary<(string, string), int> next = FoundAfterThink(sim, bot, context, actions: 1);

        Assert.NotEmpty(held);
        Assert.Empty(next.Keys.Intersect(held.Keys));
        Assert.Equal(buildings + 1, sim.Buildings.Count);
    }

    [Fact]
    public void ANetworkSpot_IsNotSearchedForAgain_WhileItWaits()
    {
        (Simulation sim, PlannerBot bot, BotContext context) = Loaded();

        int first = RouteSearches(sim, bot, context);
        int next = RouteSearches(sim, bot, context);

        // Without holding, the Relay that waits for an action is searched for again every think.
        Assert.Equal(1, first);
        Assert.Equal(0, next);
    }

    /// <summary>Searches for a Relay on the land route to the far Outposts in one think with no action.</summary>
    private static int RouteSearches(Simulation sim, PlannerBot bot, BotContext context)
    {
        int Count()
        {
            return bot.Searches.Rows().Where(row => row.Purpose == "links an Outpost on the route").Sum(row => row.Count);
        }
        int before = Count();
        FoundAfterThink(sim, bot, context, actions: 0);
        return Count() - before;
    }

    [Fact]
    public void KnownWater_IsTheExploredWaterCells_NearestTheHqFirst()
    {
        (Simulation sim, PlannerBot _, BotContext _) = Loaded();
        Building hq = sim.Buildings.First(b => b.Def.Storage == StorageRole.Hq);

        var known = new KnownWorld(sim, hq.Position);

        Assert.NotEmpty(known.Water);
        Assert.All(known.Water, cell =>
        {
            Assert.True(sim.IsExplored(cell.X, cell.Z));
            Assert.True(TerrainDefs.IsWater(sim.MapTerrainAt(cell.X, cell.Z)) || sim.RiverFlowAt(cell.X, cell.Z) is not null);
        });
        Assert.Equal(known.Water.OrderBy(cell => cell.Distance).Select(cell => cell.Distance), known.Water.Select(cell => cell.Distance));
    }
}
