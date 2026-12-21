using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Sessions.Chat;

/// <summary>The space AI's commands: <c>/spawn</c> a practice target or an arena fight, <c>/practice</c>, <c>/wake</c>, <c>/kill</c>, and <c>/ride</c>.</summary>
internal static class SpaceAiCommands
{
    private const string SpawnUsage = "/spawn practice [scale] [distance] [speed %] or /spawn fight [teams] [distance]";
    private const string PracticeUsage = "/practice <speed %: 0 to 100>";
    private const string KillUsage = "/kill [all]";
    private const string RideUsage = "/ride [id]";

    /// <summary>The arena seed <c>/spawn fight</c> numbers its fights from.</summary>
    private const int FightArenaSeed = 1;

    public static IEnumerable<ChatCommand> All()
    {
        int fights = 0;
        yield return new ChatCommand("spawn", SpawnUsage, "Spawns the target practice Patrol, or an arena fight, ahead of the ship.",
            (_, before, at) => at switch
            {
                0 => new[] { "practice", "fight" },
                1 when before[0].Equals("fight", StringComparison.OrdinalIgnoreCase) => new[] { "1v1", "2v2", "3v3" },
                _ => Array.Empty<string>()
            },
            (context, args) => Spawn(context, args, ++fights));
        yield return new ChatCommand("practice", PracticeUsage, "Sets every practice target's speed, as a share of its top speed.",
            (_, _, at) => at == 0 ? new[] { "10", "30", "50", "100" } : Array.Empty<string>(), Practice);
        yield return new ChatCommand("wake", "/wake", "Wakes the patrol nearest the ship.", (_, _, _) => Array.Empty<string>(),
            (context, _) =>
            {
                Patrol patrol = ShipCommands.InSpace(context).WakeNearestPatrol() ?? throw new ChatError("No patrol to wake.");
                return $"Woke the patrol of {patrol.Ships.Count}.";
            });
        yield return new ChatCommand("kill", KillUsage, "Destroys the awake AI ship nearest the ship as a last hit would, leaving its salvage; all destroys every awake one.",
            (_, _, at) => at == 0 ? new[] { "all" } : Array.Empty<string>(), Kill);
        yield return new ChatCommand("ride", RideUsage, "Rides along with the nearest AI ship, or one by id.", (_, _, _) => Array.Empty<string>(),
            (context, args) =>
            {
                ShipCommands.InSpace(context);
                int? target = ChatArgs.At(args, 0) is string id ? (int)ChatArgs.Number(id, RideUsage) + 1 : null;
                return context.View.RideWith(target) ? "Riding along." : throw new ChatError("No AI ship to ride with.");
            });
    }

    private static string Spawn(ChatContext context, IReadOnlyList<string> args, int fight)
    {
        StarSystem system = ShipCommands.InSpace(context);
        string what = ChatArgs.Required(args, 0, SpawnUsage).ToLowerInvariant();
        if (what == "practice")
        {
            float scale = ChatArgs.At(args, 1) is string s ? ChatArgs.Number(s, SpawnUsage) : 1f;
            float ahead = ChatArgs.At(args, 2) is string d ? ChatArgs.Number(d, SpawnUsage) : 1_000f;
            float speed = ChatArgs.At(args, 3) is string p ? ChatArgs.Number(p, SpawnUsage) : 50f;
            if (scale <= 0f || speed <= 0f || speed > 100f)
            {
                throw new ChatError($"The scale is above 0 and the speed 1 to 100 (%). Usage: {SpawnUsage}");
            }
            system.SpawnPracticeTarget(scale, ahead, speed / 100f);
            return $"Target practice: a Patrol x{ChatArgs.Amount(scale)}, {ChatArgs.Amount(ahead)} m ahead at {ChatArgs.Amount(speed)}% speed (/practice sets its speed).";
        }
        if (what == "fight")
        {
            ArenaTeams teams = ArenaTeams.Parse(ChatArgs.At(args, 1) ?? "1v1");
            float ahead = ChatArgs.At(args, 2) is string d ? ChatArgs.Number(d, SpawnUsage) : 2_000f;
            Ship ship = system.Ship!;
            Arena.Place(system, teams, ship.Position + ship.Forward * ahead, Arena.FightSeed(FightArenaSeed, fight));
            return $"A {ChatArgs.At(args, 1) ?? "1v1"} fight {ChatArgs.Amount(ahead)} m ahead.";
        }
        throw new ChatError($"Spawn practice or fight. Usage: {SpawnUsage}");
    }

    private static string Practice(ChatContext context, IReadOnlyList<string> args)
    {
        StarSystem system = ShipCommands.InSpace(context);
        float speed = ChatArgs.Number(ChatArgs.Required(args, 0, PracticeUsage), PracticeUsage);
        if (speed < 0f || speed > 100f)
        {
            throw new ChatError($"The speed is 0 to 100 (%). Usage: {PracticeUsage}");
        }
        if (system.SetPracticeSpeed(speed / 100f) == 0)
        {
            throw new ChatError("No practice targets. /spawn practice makes one.");
        }
        return $"Target speed {ChatArgs.Amount(speed)}% ({ChatArgs.Amount(MathF.Round(ShipDef.Patrol.TopSpeed * speed / 100f))} m/s).";
    }

    private static string Kill(ChatContext context, IReadOnlyList<string> args)
    {
        StarSystem system = ShipCommands.InSpace(context);
        if (ChatArgs.At(args, 0) is string word)
        {
            if (!word.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                throw new ChatError($"Usage: {KillUsage}");
            }
            List<AiShip> awake = system.AiShips.Where(a => a.Ship is not null).ToList();
            foreach (AiShip ai in awake)
            {
                system.SetAiHull(ai, 0f);
            }
            return awake.Count > 0 ? $"Destroyed {awake.Count} AI ships." : throw new ChatError("No AI ship is awake.");
        }
        AiShip nearest = system.NearestAwakeAiShip() ?? throw new ChatError("No AI ship is awake.");
        system.SetAiHull(nearest, 0f);
        return $"Destroyed the {nearest.Def.Name}.";
    }
}
