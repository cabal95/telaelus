using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Planning;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

/// <summary>Storage on the empty map (HQ in the corner at fine cells 84..93, 2..17), prepared with the debug tools.</summary>
public class StorageTests
{
    private static void Play(PlannerBot bot, BotContext context, double seconds)
    {
        double end = context.Time + seconds;
        while (context.Time < end)
        {
            context.ActionsLeft = context.Settings.ActionsPerThink;
            bot.Think(context);
            for (int i = 0; i < 30; i++)
            {
                context.Sim.Step(BotRun.StepSeconds);
            }
            context.Time += 1;
        }
    }

    private static (PlannerBot Bot, BotContext Context) Bot(Simulation sim, string goal)
    {
        var context = new BotContext(sim, new RunRecorder() { Log = new List<string>() }, new BotSettings(), new BotRandom(1));
        return (new PlannerBot(Goal.Parse(goal), context), context);
    }

    internal static string Dump(BotContext context)
    {
        Simulation sim = context.Sim;
        return string.Join("\n", context.Recorder.Log!) + "\n" + string.Join("\n", sim.Buildings.Select(b => $"{b.Def.Name} #{b.Id} L{b.Level} on={b.Enabled} online={b.Online} {sim.BuildingStatusOf(b).State} {sim.BuildingStatusOf(b).IdleReason}"))
            + $"\nPower {sim.Capacity(CapacityType.Power).State} {sim.Capacity(CapacityType.Power).Supply}/{sim.Capacity(CapacityType.Power).Demand}";
    }

    [Fact]
    public void WoodAtItsLimitIsPlentyUnlessWaitedOn()
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.SeedStockpile(ResourceType.Wood, sim.StorageLimit(ResourceType.Wood));

        Assert.True(StorageManager.IsPlenty(sim, ResourceType.Wood, _ => false));
        Assert.False(StorageManager.IsPlenty(sim, ResourceType.Wood, r => r == ResourceType.Wood));
        Assert.False(StorageManager.IsPlenty(sim, ResourceType.Stone, _ => false));
    }

    [Fact]
    public void PlentyWoodBuildsNoStoreNoLumberCampAndNoTruck()
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.TeleportPlayer(28f, 14f);
        sim.Debug.PlaceField(ResourceType.Wood, 8, 6);
        sim.Debug.PlaceBuilding(BuildingType.LumberCamp, 37, 20, Facing.South);
        sim.Debug.PlaceBuilding(BuildingType.Depot, 44, 12, Facing.South);
        sim.Debug.SeedStockpile(ResourceType.Wood, sim.StorageLimit(ResourceType.Wood));
        int trucks = sim.Trucks.Count;
        (PlannerBot bot, BotContext context) = Bot(sim, "item:Wood:40");

        Play(bot, context, 60);

        Assert.Equal(1, sim.Buildings.Count(b => b.Type == BuildingType.LumberCamp));
        Assert.DoesNotContain(sim.Buildings, b => b.Def.Storage is StorageRole.ClassStore or StorageRole.Silo);
        Assert.Equal(trucks, sim.Trucks.Count);
    }

    [Fact]
    public void ABatchOverTheLimitNeedsOneStockyardAndNoMore()
    {
        var sim = new Simulation(WorldSettings.Empty);
        var batch = new Dictionary<ResourceType, float>
        {
            [ResourceType.Wood] = 150f
        };

        Assert.False(StorageManager.Fits(sim, new ResourceAmount(ResourceType.Wood, 150f)));
        Assert.Equal((new BuildingKey(BuildingType.Stockyard, 1), (ResourceType?)ResourceType.Wood), StorageManager.StoreNeeded(sim, batch, 0f));

        sim.Debug.PlaceBuilding(BuildingType.Stockyard, 48, 14, Facing.South);

        Assert.True(StorageManager.Fits(sim, new ResourceAmount(ResourceType.Wood, 150f)));
        Assert.Null(StorageManager.StoreNeeded(sim, batch, 0f));
    }

    [Fact]
    public void AnIdlePoweredLumberMillOnPlentyWoodIsShedFirst()
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.TeleportPlayer(44f, 14f);
        sim.Debug.PlaceField(ResourceType.Wood, 12, 6);
        sim.Debug.SeedStockpile(ResourceType.Wood, sim.StorageLimit(ResourceType.Wood));
        sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 60, 4, Facing.South);
        sim.Debug.PlaceBuilding(BuildingType.Smelter, 42, 30, Facing.South, level: 2);
        sim.Debug.PlaceBuilding(BuildingType.Smelter, 50, 30, Facing.South, level: 2);
        sim.Debug.PlaceBuilding(BuildingType.Smelter, 58, 30, Facing.South, level: 2);
        Building lumberMill = sim.Debug.PlaceBuilding(BuildingType.LumberCamp, 53, 20, Facing.South, level: 2);
        (PlannerBot bot, BotContext context) = Bot(sim, "item:Steel:5");

        Play(bot, context, 3);

        Assert.False(lumberMill.Enabled);
        Assert.StartsWith("switch off Lumber Mill", context.Recorder.Log![0][8..]);
    }

    [Fact]
    public void ThePoolIsFullForAMakerThatCannotUnloadOneCycle()
    {
        var sim = new Simulation(WorldSettings.Empty);
        // The HQ's pool is 150 Cargo: 149 Iron and 3 Copper Wire (a quarter each) leave a quarter free.
        sim.Debug.SeedStockpile(ResourceType.Iron, 149f);
        sim.Debug.SeedStockpile(ResourceType.CopperWire, 3f);

        Assert.Equal(1f, sim.RoomFor(ResourceType.CopperWire), 2);
        Assert.True(StorageManager.CargoFull(sim, ResourceType.CopperWire));
        Assert.False(StorageManager.CargoFull(sim, ResourceType.Circuit));
    }
}
