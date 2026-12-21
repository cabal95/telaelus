using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Sessions.Chat;

/// <summary>The planet's commands: <c>/build</c>, <c>/field</c>, <c>/research</c>, <c>/time</c>, <c>/reveal</c>, and <c>/kit</c>.</summary>
internal static class PlanetCommands
{
    private const string BuildUsage = "/build <building> [level]";
    private const string FieldUsage = "/field <resource> [amount], /field amount <n>, or /field remove";
    private const string ResearchUsage = "/research complete <project|all> or /research start <project>";
    private const string TimeUsage = "/time <0 to 1|dawn|noon|dusk|midnight>";

    private static readonly IReadOnlyList<(string Name, BuildingType Value)> Buildings =
        Enum.GetValues<BuildingType>().Select(t => (ChatNames.Of(BuildingDefs.For(t).Name), t)).ToList();

    private static readonly IReadOnlyList<(string Name, ResearchProject Value)> Projects =
        Enum.GetValues<ResearchProject>().Select(p => (ChatNames.Of(ResearchDefs.For(p).Name), p)).ToList();

    private static readonly IReadOnlyList<(string Name, ResourceType Value)> Deposits =
        ResourceCommands.Names.Where(n => ResourceDefs.For(n.Value).Kind == ResourceKind.Deposit).ToList();

    private static readonly IReadOnlyList<(string Name, float Value)> Times = new[]
    {
        ("midnight", 0f),
        ("dawn", 0.2f),
        ("noon", 0.5f),
        ("dusk", 0.8f)
    };

    public static IEnumerable<ChatCommand> All()
    {
        yield return new ChatCommand("build", BuildUsage, "Places a building at the build pointer, built and free, facing as the build tool would.",
            (_, _, at) => at == 0 ? Buildings.Select(b => b.Name) : Array.Empty<string>(), Build);
        yield return new ChatCommand("field", FieldUsage, "Places a resource field on the map cell under the build pointer, sets the amount left in it, or removes it.",
            (_, _, at) => at == 0 ? Deposits.Select(d => d.Name).Prepend("remove").Prepend("amount") : Array.Empty<string>(), Field);
        yield return new ChatCommand("research", ResearchUsage, "Completes a research project (its fee counted as paid), or every one, or starts one.",
            (_, before, at) => at switch
            {
                0 => new[] { "complete", "start" },
                1 when before[0].Equals("complete", StringComparison.OrdinalIgnoreCase) => Projects.Select(p => p.Name).Prepend("all"),
                1 => Projects.Select(p => p.Name),
                _ => Array.Empty<string>()
            },
            Research);
        yield return new ChatCommand("time", TimeUsage, "Sets the planet's time of day (0 midnight, 0.5 noon).",
            (_, _, at) => at == 0 ? Times.Select(t => t.Name) : Array.Empty<string>(),
            (context, args) =>
            {
                string word = ChatArgs.Required(args, 0, TimeUsage);
                float time = ChatNames.Find(Times, word) ?? ChatArgs.Number(word, TimeUsage);
                if (time > 1f)
                {
                    throw new ChatError($"The time of day is 0 to 1. Usage: {TimeUsage}");
                }
                OnPlanet(context).Debug.SetTimeOfDay(time % 1f);
                return $"Time of day {ChatArgs.Amount(time)}.";
            });
        yield return new ChatCommand("reveal", "/reveal", "Clears the fog of war on the planet.", (_, _, _) => Array.Empty<string>(),
            (context, _) =>
            {
                OnPlanet(context).Debug.RevealAll();
                return "The map is revealed.";
            });
        yield return new ChatCommand("kit", "/kit", "Deploys an outpost kit, free, near the player while scouting.", (_, _, _) => Array.Empty<string>(), Kit);
    }

    /// <summary>The planet the player is on, or a refusal in space.</summary>
    private static Simulation OnPlanet(ChatContext context) =>
        context.Session.Location == Location.Planet ? context.Session.Planet : throw new ChatError("Only on a planet.");

    private static string Build(ChatContext context, IReadOnlyList<string> args)
    {
        Simulation planet = OnPlanet(context);
        BuildingType type = ChatArgs.Named(Buildings, ChatArgs.Required(args, 0, BuildUsage), "building");
        int level = ChatArgs.At(args, 1) is string word ? (int)ChatArgs.Number(word, BuildUsage) : 1;
        (int x, int z, Facing facing) = context.View.BuildAnchor(type) ?? throw new ChatError("Point at the ground where it goes.");
        planet.Debug.PlaceBuilding(type, x, z, facing, level);
        return $"Built a {BuildingDefs.For(type).Name}.";
    }

    private static string Field(ChatContext context, IReadOnlyList<string> args)
    {
        Simulation planet = OnPlanet(context);
        string first = ChatArgs.Required(args, 0, FieldUsage);
        (int fineX, int fineZ) = context.View.PointerCell ?? throw new ChatError("Point at the ground where it goes.");
        int x = fineX / Simulation.FineCellsPerMapCell;
        int z = fineZ / Simulation.FineCellsPerMapCell;
        switch (first.ToLowerInvariant())
        {
            case "remove":
                planet.Debug.RemoveField(x, z);
                return "Field removed.";
            case "amount":
                float amount = ChatArgs.Number(ChatArgs.Required(args, 1, FieldUsage), FieldUsage);
                planet.Debug.SetFieldAmount(x, z, amount);
                return $"Field amount {ChatArgs.Amount(amount)}.";
            default:
                ResourceType type = ChatArgs.Named(Deposits, first, "deposit");
                ResourceField field = ChatArgs.At(args, 1) is string word
                    ? planet.Debug.PlaceField(type, x, z, ChatArgs.Number(word, FieldUsage))
                    : planet.Debug.PlaceField(type, x, z);
                return $"A {ResourceDefs.For(type).Name} field of {ChatArgs.Amount(field.Amount)}.";
        }
    }

    private static string Research(ChatContext context, IReadOnlyList<string> args)
    {
        Simulation planet = context.Session.Planet;
        string verb = ChatArgs.Required(args, 0, ResearchUsage).ToLowerInvariant();
        string which = ChatArgs.Required(args, 1, ResearchUsage);
        if (verb == "complete")
        {
            IEnumerable<ResearchProject> projects = which.Equals("all", StringComparison.OrdinalIgnoreCase)
                ? Projects.Select(p => p.Value)
                : new[] { ChatArgs.Named(Projects, which, "research project") };
            int done = 0;
            foreach (ResearchProject project in projects)
            {
                planet.Debug.SetResearchProgress(project, ResearchDefs.For(project).Work);
                done++;
            }
            return done == 1 ? $"Researched {ResearchDefs.For(projects.First()).Name}." : $"Researched all {done} projects.";
        }
        if (verb == "start")
        {
            ResearchProject project = ChatArgs.Named(Projects, which, "research project");
            return planet.StartResearch(project)
                ? $"Researching {ResearchDefs.For(project).Name}."
                : throw new ChatError($"Cannot start {ResearchDefs.For(project).Name}: it is {planet.StateOf(project)} or its fee is short.");
        }
        throw new ChatError($"Usage: {ResearchUsage}");
    }

    private static string Kit(ChatContext context, IReadOnlyList<string> _)
    {
        Simulation planet = OnPlanet(context);
        if (!planet.Scouting)
        {
            throw new ChatError("Only while scouting a planet with no base.");
        }
        (int x, int z) = planet.KitSpotNear(planet.Player.Position, Facing.North) ?? throw new ChatError("No room for an outpost near the player.");
        return planet.DeployOutpostKit(x, z, Facing.North) is not null ? "Outpost deployed." : throw new ChatError("The outpost could not be deployed there.");
    }
}
