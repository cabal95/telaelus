using System.Linq;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Sessions.Chat;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>Chat and admin commands (docs/blueprints/chat.md): parsing, names and completion, the admin check, and the first command set.</summary>
public class ChatCommandsTests
{
    /// <summary>A stand-in for the game's view: a fixed build pointer, and the speed it was given.</summary>
    private sealed class FakeView : IChatHost
    {
        public (int X, int Z)? PointerCell { get; set; }

        public (int X, int Z, Facing Facing)? BuildAnchor(BuildingType type) => PointerCell is (int x, int z) ? (x, z, Facing.North) : null;

        public bool RideWith(int? targetId) => false;

        public float Speed { get; set; } = 1f;
    }

    /// <summary>Sends a line as the local player; returns the lines it added.</summary>
    private static ChatLine[] Send(Session session, string text, string sender = ChatCommands.Player)
    {
        long before = session.Chat.Log.Lines.Count == 0 ? 0 : session.Chat.Log.Lines[^1].Seq;
        session.Chat.Send(sender, text);
        return session.Chat.Log.Lines.Where(l => l.Seq > before).ToArray();
    }

    /// <summary>The reply to a command (the line after it), and its kind.</summary>
    private static (ChatKind Kind, string Text) Reply(Session session, string command)
    {
        ChatLine[] lines = Send(session, command);
        Assert.Equal(2, lines.Length);
        Assert.Equal(ChatKind.Command, lines[0].Kind);
        return (lines[1].Kind, lines[1].Text);
    }

    private static float Stored(Session session, ResourceType type) =>
        session.Planet.Stockpile.TryGetValue(type, out float amount) ? amount : 0f;

    [Fact]
    public void APlainLine_IsAMessage_AndRunsNothing()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);

        ChatLine[] lines = Send(session, "  hello there ");

        Assert.Equal(new[] { (ChatKind.Message, "You", "hello there") }, lines.Select(l => (l.Kind, l.Sender, l.Text)));
        Assert.Equal(0, session.AdminCommandsUsed);
    }

    [Fact]
    public void Commands_IgnoreCase_AndAMissSuggests()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);

        Assert.Equal((ChatKind.Reply, "Gave 5 Stone."), Reply(session, "/GIVE Stone 5"));
        Assert.Equal((ChatKind.Error, "No command /giv. Did you mean give? /help lists them."), Reply(session, "/giv stone 5"));
        Assert.Equal((ChatKind.Error, "Usage: /give <resource|raw|all> <amount|max>"), Reply(session, "/give stone"));
        Assert.Equal((ChatKind.Error, "x is not a number. Usage: /give <resource|raw|all> <amount|max>"), Reply(session, "/give stone x"));
    }

    [Fact]
    public void AMisspelledResource_SuggestsTheNearestNames()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);

        Assert.Equal((ChatKind.Error, "No resource iron_ingot. Did you mean iron_ore or iron?"), Reply(session, "/give iron_ingot 5"));
    }

    [Fact]
    public void Give_OnAPlanet_FillsStorage_NeverPastItsRoom()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);
        float room = session.Planet.RoomFor(ResourceType.IronOre);
        Assert.Equal(60f, room);

        Assert.Equal((ChatKind.Reply, "Gave 50 Iron Ore."), Reply(session, "/give iron_ore 50"));
        Assert.Equal(50f, Stored(session, ResourceType.IronOre));

        Assert.Equal((ChatKind.Reply, "Gave 10 Iron Ore (storage full)."), Reply(session, "/give iron_ore 1000000"));
        Assert.Equal(room, Stored(session, ResourceType.IronOre), 0.01f);
        Assert.Equal((ChatKind.Error, "No room for Iron Ore in storage."), Reply(session, "/give iron_ore max"));
    }

    [Fact]
    public void GiveAll_FillsEveryResourceWithItsOwnLimit_ButNotTheCargoPool()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);

        Reply(session, "/give all max");

        Assert.Equal(0f, session.Planet.RoomFor(ResourceType.IronOre), 0.01f);
        Assert.Equal(0f, session.Planet.RoomFor(ResourceType.RocketFuel), 0.01f);
        Assert.Equal(1_000f, Stored(session, ResourceType.Water));
        Assert.Equal(0f, Stored(session, ResourceType.Iron));
        Assert.Equal(0f, Stored(session, ResourceType.HullPlate));
    }

    [Fact]
    public void GiveRaw_TakesNoMadeGoods()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);

        Reply(session, "/give raw max");

        Assert.True(Stored(session, ResourceType.Coal) > 0f);
        Assert.Equal(0f, Stored(session, ResourceType.RocketFuel));
        Assert.Equal(0f, Stored(session, ResourceType.Iron));
    }

    [Fact]
    public void AFactoryItem_InSpace_GoesInTheHold_UpToItsRoom()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        float room = session.Hold.RoomFor(ResourceType.HullPlate);

        (ChatKind kind, string text) = Reply(session, "/give hull_plate max");

        Assert.Equal((ChatKind.Reply, $"Gave {room} Hull Plate."), (kind, text));
        Assert.Equal(room, session.Hold.Amount(ResourceType.HullPlate));
        Assert.Equal(0f, session.Hold.RoomFor(ResourceType.HullPlate));
    }

    [Fact]
    public void Take_RemovesFromStorage()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);
        Reply(session, "/give stone 50");

        Assert.Equal((ChatKind.Reply, "Took 20 Stone."), Reply(session, "/take stone 20"));
        Assert.Equal(30f, Stored(session, ResourceType.Stone));
        Assert.Equal((ChatKind.Reply, "Took 30 Stone."), Reply(session, "/take stone all"));
        Assert.Equal((ChatKind.Error, "No Stone in storage."), Reply(session, "/take stone all"));
    }

    [Fact]
    public void FuelHullAndRepair_SetTheShipsCondition()
    {
        using Session session = StartTestHelpers.NewInSpace(1);

        Assert.Equal((ChatKind.Reply, "Fuel 10."), Reply(session, "/fuel 10"));
        Assert.Equal((ChatKind.Reply, "Hull 40."), Reply(session, "/hull 40"));
        Assert.Equal(10f, session.System.Fuel);
        Reply(session, "/repair");
        Assert.Equal((ShipDef.Scout.FuelCapacity, ShipDef.Scout.Hull), (session.System.Fuel, session.System.Hull));
    }

    [Fact]
    public void Practice_SetsEveryPracticeTargetsSpeed()
    {
        using Session session = StartTestHelpers.NewInSpace(1);

        Assert.Equal((ChatKind.Error, "No practice targets. /spawn practice makes one."), Reply(session, "/practice 30"));
        Reply(session, "/spawn practice");
        Reply(session, "/spawn practice 2 1500");

        TargetPractice[] targets = session.System.AiShips.Select(ai => ai.Practice).OfType<TargetPractice>().ToArray();
        Assert.Equal(2, targets.Length);

        Assert.Equal((ChatKind.Reply, $"Target speed 30% ({System.MathF.Round(ShipDef.Patrol.TopSpeed * 0.3f)} m/s)."), Reply(session, "/practice 30"));
        Assert.All(targets, t => Assert.Equal(0.3f, t.SpeedShare));
        Assert.Equal(ChatKind.Reply, Reply(session, "/practice 0").Kind);
        Assert.All(targets, t => Assert.Equal(0f, t.SpeedShare));
        Assert.Equal((ChatKind.Error, "The speed is 0 to 100 (%). Usage: /practice <speed %: 0 to 100>"), Reply(session, "/practice 120"));
        Assert.Equal((ChatKind.Error, "Usage: /practice <speed %: 0 to 100>"), Reply(session, "/practice"));
    }

    [Fact]
    public void SpaceCommands_RefuseOnAPlanet_AndPlanetCommandsInSpace()
    {
        using Session planet = StartTestHelpers.NewOnPlanet(1);
        using Session space = StartTestHelpers.NewInSpace(1);

        Assert.Equal((ChatKind.Error, "Only in space."), Reply(planet, "/tp ii"));
        Assert.Equal((ChatKind.Error, "Only on a planet."), Reply(space, "/time noon"));
    }

    [Fact]
    public void Tp_PutsTheShipOutsideAPointsArrivalSphere_NoseToward_IT()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        PointOfInterest field = session.System.Points.First(p => p.Kind == PointKind.Field);

        Assert.Equal((ChatKind.Reply, $"At {field.Name}."), Reply(session, $"/tp {ChatNames.Of(field.Name)} 500"));

        Ship ship = session.System.Ship!;
        Assert.Equal(field.ArrivalRadius + 500, SpacePos.Distance(ship.Position, field.Center), 0.5);
        Assert.Equal(1f, ship.Forward.Dot(CruiseDrive.Direction(ship.Position, field.Center)), 0.001f);
    }

    [Fact]
    public void ResearchComplete_FinishesAProject_OrEveryOne()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);

        Reply(session, "/research complete material_transfer");
        Assert.Equal(ResearchState.Complete, session.Planet.StateOf(ResearchProject.MaterialTransfer));

        Reply(session, "/research complete all");
        Assert.All(System.Enum.GetValues<ResearchProject>(), p => Assert.Equal(ResearchState.Complete, session.Planet.StateOf(p)));
    }

    [Fact]
    public void Time_SetsTheTimeOfDay_ByNumberOrName()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);

        Reply(session, "/time noon");
        Assert.Equal(0.5f, session.Planet.TimeOfDay);
        Reply(session, "/time 0.9");
        Assert.Equal(0.9f, session.Planet.TimeOfDay);
    }

    [Fact]
    public void FieldAndSpeed_UseTheView()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);
        Assert.Equal((ChatKind.Error, "This command needs the game's view."), Reply(session, "/speed 4"));
        var view = new FakeView();
        session.Chat.Host = view;

        Assert.Equal((ChatKind.Reply, "Speed x4."), Reply(session, "/speed 4"));
        Assert.Equal(4f, view.Speed);
        Assert.Equal((ChatKind.Error, "The speed is 0.25 to 8. Usage: /speed [0.25 to 8]"), Reply(session, "/speed 9"));
        Reply(session, "/speed");
        Assert.Equal(1f, view.Speed);

        Assert.Equal((ChatKind.Error, "Point at the ground where it goes."), Reply(session, "/field quartz 300"));
        view.PointerCell = (1, 1);
        session.Planet.Debug.ResetToEmptyMap();
        Assert.Equal((ChatKind.Reply, "A Quartz field of 300."), Reply(session, "/field quartz 300"));
        Assert.Equal(300f, session.Planet.FieldAt(1, 1)!.Amount);
        Reply(session, "/field amount 40");
        Assert.Equal(40f, session.Planet.FieldAt(1, 1)!.Amount);
    }

    [Fact]
    public void ANonAdmin_IsRefused_AndNothingChanges()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);

        ChatLine[] lines = Send(session, "/give stone 5", "Guest");

        Assert.Equal((ChatKind.Error, "Only an admin can use /give."), (lines[1].Kind, lines[1].Text));
        Assert.Equal(0f, Stored(session, ResourceType.Stone));
        Assert.Equal(ChatKind.Reply, Send(session, "/help", "Guest")[1].Kind);
    }

    [Fact]
    public void AdminCommands_AreCounted_AndTheCountIsSaved()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);
        Reply(session, "/give stone 5");
        Reply(session, "/time noon");
        Reply(session, "/help");
        Reply(session, "/give nothing 5");

        Assert.Equal(2, session.AdminCommandsUsed);
        using Session loaded = Session.FromSave(session.StartSim.Save(), session.Save());
        Assert.Equal(2, loaded.AdminCommandsUsed);
    }

    [Fact]
    public void Completion_ListsTheTopMatches_ForTheWordBeingTyped()
    {
        using Session session = StartTestHelpers.NewOnPlanet(1);

        ChatCompletion command = session.Chat.Complete("/gi");
        Assert.Equal(new[] { "give" }, command.Choices);
        Assert.Equal("/give <resource|raw|all> <amount|max>", command.Usage);
        Assert.Equal(1, command.WordStart);

        ChatCompletion resource = session.Chat.Complete("/give hu");
        Assert.Equal(new[] { "hull_plate", "hull_section" }, resource.Choices);
        Assert.Equal(6, resource.WordStart);

        Assert.Equal(new[] { "max" }, session.Chat.Complete("/give iron_ore ").Choices);
        Assert.Equal(ChatNames.Shown, session.Chat.Complete("/give ").Choices.Count);
        Assert.Equal(new[] { "iron_ore", "iron" }, session.Chat.Complete("/give iron").Choices);
        Assert.Empty(session.Chat.Complete("hello").Choices);
    }

    [Fact]
    public void Names_AreLowercase_WithUnderscoresForSpaces()
    {
        Assert.Equal("hull_plate", ChatNames.Of("Hull Plate"));
        Assert.Equal("ii_gas_giant", ChatNames.Of("II, Gas giant"));
        Assert.Equal("iii_station", ChatNames.Of("  III   Station "));
    }
}
