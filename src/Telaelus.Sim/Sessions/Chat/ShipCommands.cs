using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Sessions.Chat;

/// <summary>The ship's commands: its fuel and hull (<c>/fuel</c>, <c>/hull</c>, <c>/repair</c>, <c>/wreck</c>) and moving it in space (<c>/tp</c>, <c>/face</c>).</summary>
internal static class ShipCommands
{
    private const string FuelUsage = "/fuel <amount|max>";
    private const string HullUsage = "/hull <amount|max>";
    private const string TpUsage = "/tp <point> [distance] or /tp over <planet> <altitude>";
    private const string FaceUsage = "/face <point>";

    /// <summary>How far past a point's arrival sphere (or a planet's surface) <c>/tp</c> puts the ship by default (m).</summary>
    public const float TpDistance = 1_000f;

    private static readonly string[] Max = { "max" };

    public static IEnumerable<ChatCommand> All()
    {
        yield return new ChatCommand("fuel", FuelUsage, "Sets the ship's fuel.", (_, _, at) => at == 0 ? Max : Array.Empty<string>(),
            (context, args) => SetFuel(context, ChatArgs.NumberOrMax(ChatArgs.Required(args, 0, FuelUsage), FuelUsage)));
        yield return new ChatCommand("hull", HullUsage, "Sets the ship's hull.", (_, _, at) => at == 0 ? Max : Array.Empty<string>(),
            (context, args) => SetHull(context, ChatArgs.NumberOrMax(ChatArgs.Required(args, 0, HullUsage), HullUsage)));
        yield return new ChatCommand("repair", "/repair", "Fills the ship's fuel and hull.", (_, _, _) => Array.Empty<string>(),
            (context, _) =>
            {
                context.Session.System.SetCondition(ShipDef.Scout.FuelCapacity, ShipDef.Scout.Hull);
                return "Fuel and hull full.";
            });
        yield return new ChatCommand("wreck", "/wreck", "Wrecks the ship in space, to test the tow.", (_, _, _) => Array.Empty<string>(),
            (context, _) =>
            {
                InSpace(context).WreckNow();
                return "Wrecked.";
            });
        yield return new ChatCommand("tp", TpUsage, "Puts the ship near a point of interest, at rest with its nose toward it, or over a planet at an altitude.",
            TpChoices, Teleport);
        yield return new ChatCommand("face", FaceUsage, "Turns the ship's nose to a point of interest.",
            (context, _, at) => at == 0 ? PointNames(context) : Array.Empty<string>(),
            (context, args) =>
            {
                StarSystem system = InSpace(context);
                PointOfInterest point = Point(system, ChatArgs.Required(args, 0, FaceUsage));
                system.FaceShip(point);
                return $"Facing {point.Name}.";
            });
    }

    private static string SetFuel(ChatContext context, float? fuel)
    {
        context.Session.System.SetCondition(fuel: fuel ?? ShipDef.Scout.FuelCapacity);
        return $"Fuel {ChatArgs.Amount(context.Session.System.Fuel)}.";
    }

    private static string SetHull(ChatContext context, float? hull)
    {
        context.Session.System.SetCondition(hull: hull ?? ShipDef.Scout.Hull);
        return $"Hull {ChatArgs.Amount(context.Session.System.Hull)}.";
    }

    /// <summary>The system with the ship in it, or a refusal on a planet.</summary>
    public static StarSystem InSpace(ChatContext context)
    {
        StarSystem system = context.Session.System;
        return context.Session.Location == Location.Space && system.Ship is not null ? system : throw new ChatError("Only in space.");
    }

    private static IEnumerable<string> PointNames(ChatContext context) => context.Session.System.Points.Select(p => ChatNames.Of(p.Name));

    private static IEnumerable<string> TpChoices(ChatContext context, IReadOnlyList<string> before, int at)
    {
        if (at == 0)
        {
            return PointNames(context).Prepend("over");
        }
        if (at == 1 && before[0].Equals("over", StringComparison.OrdinalIgnoreCase))
        {
            return context.Session.System.PlanetBodies.Select(p => ChatNames.Of(p.Name));
        }
        return Array.Empty<string>();
    }

    private static PointOfInterest Point(StarSystem system, string word) =>
        system.Points[ChatArgs.Named(system.Points.Select(p => (ChatNames.Of(p.Name), p.Index)).ToList(), word, "point of interest")];

    private static string Teleport(ChatContext context, IReadOnlyList<string> args)
    {
        StarSystem system = InSpace(context);
        string first = ChatArgs.Required(args, 0, TpUsage);
        if (first.Equals("over", StringComparison.OrdinalIgnoreCase))
        {
            int index = ChatArgs.Named(system.PlanetBodies.Select(p => (ChatNames.Of(p.Name), p.Index)).ToList(), ChatArgs.Required(args, 1, TpUsage), "planet");
            PlanetBody planet = system.PlanetBodies[index];
            float altitude = ChatArgs.Number(ChatArgs.Required(args, 2, TpUsage), TpUsage);
            system.MoveShip(planet.Center + new Vector3(0f, planet.Radius + altitude, 0f), Quaternion.Identity, Vector3.Zero);
            return $"Over {planet.Name} at {ChatArgs.Amount(altitude)} m.";
        }
        PointOfInterest point = Point(system, first);
        float distance = ChatArgs.At(args, 1) is string word ? ChatArgs.Number(word, TpUsage) : TpDistance;
        double reach = (point.Planet is PlanetBody body ? body.Radius : point.ArrivalRadius) + distance;
        Vector3 away = CruiseDrive.Direction(point.Center, system.Ship!.Position);
        system.MoveShipNear(point, away * (float)reach);
        return $"At {point.Name}.";
    }
}
