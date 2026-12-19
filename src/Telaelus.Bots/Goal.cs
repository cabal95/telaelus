using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots;

/// <summary>
/// What a bill of materials (and later a bot) works toward. The text form is what the command line
/// takes: <c>launch</c>, <c>tier:3</c>, <c>item:Steel:100</c>, or <c>building:Smelter:2</c>.
/// </summary>
public abstract record Goal
{
    /// <summary>Whether the goal is met in a running simulation.</summary>
    public abstract bool IsMet(Simulation sim);

    /// <summary>Parses a goal; throws <see cref="FormatException"/> naming what was wrong.</summary>
    public static Goal Parse(string text)
    {
        string[] parts = text.Split(':');
        string kind = parts[0].Trim().ToLowerInvariant();
        switch (kind)
        {
            case "launch" when parts.Length == 1:
                return new LaunchGoal();
            case "tier" when parts.Length == 2:
                if (int.TryParse(parts[1], out int tier) && tier >= 2 && tier <= ResourceDefs.MaxTier)
                {
                    return new TierGoal(tier);
                }
                throw new FormatException($"A tier goal takes a tier from 2 to {ResourceDefs.MaxTier}: \"{text}\".");
            case "item" when parts.Length == 3:
                if (Names.FindResource(parts[1]) is not ResourceType resource)
                {
                    throw new FormatException($"Unknown resource \"{parts[1]}\". Resources: {Names.AllResources()}");
                }
                if (!int.TryParse(parts[2], out int count) || count < 1)
                {
                    throw new FormatException($"An item goal takes a count of at least 1: \"{text}\".");
                }
                return new ItemGoal(resource, count);
            case "building" when parts.Length is 2 or 3:
                if (Names.FindBuilding(parts[1]) is not (BuildingType type, int named))
                {
                    throw new FormatException($"Unknown building \"{parts[1]}\". Buildings: {Names.AllBuildings()}");
                }
                int level = named;
                if (parts.Length == 3 && (!int.TryParse(parts[2], out level) || level < 1 || level > BuildingDefs.Levels(type)))
                {
                    throw new FormatException($"{type} has levels 1 to {BuildingDefs.Levels(type)}: \"{text}\".");
                }
                if (!BuildingDefs.For(type, level).Buildable)
                {
                    throw new FormatException($"{Names.Of(type, level)} cannot be built.");
                }
                return new BuildingGoal(type, level);
            default:
                throw new FormatException(
                    $"Unknown goal \"{text}\". Goals: launch, tier:<n>, item:<resource>:<count>, building:<type>[:<level>].");
        }
    }
}

/// <summary>Launch one ship: the bill in storage and a Shipyard to launch from, then the launch.</summary>
public sealed record LaunchGoal : Goal
{
    public override bool IsMet(Simulation sim)
    {
        return sim.ShipsLaunched >= 1;
    }

    public override string ToString()
    {
        return "launch";
    }
}

/// <summary>The unlocked tier is at least <see cref="Tier"/>.</summary>
public sealed record TierGoal(int Tier) : Goal
{
    public override bool IsMet(Simulation sim)
    {
        return sim.UnlockedTier >= Tier;
    }

    public override string ToString()
    {
        return $"tier:{Tier}";
    }
}

/// <summary>Storage holds at least <see cref="Count"/> of a resource.</summary>
public sealed record ItemGoal(ResourceType Resource, int Count) : Goal
{
    public override bool IsMet(Simulation sim)
    {
        return sim.Stockpile.TryGetValue(Resource, out float held) && held >= Count;
    }

    public override string ToString()
    {
        return $"item:{Resource}:{Count}";
    }
}

/// <summary>A building of a type stands at the level or above.</summary>
public sealed record BuildingGoal(BuildingType Type, int Level) : Goal
{
    public override bool IsMet(Simulation sim)
    {
        return sim.Buildings.Any(building => building.Type == Type && building.Level >= Level);
    }

    public override string ToString()
    {
        return $"building:{Type}:{Level}";
    }
}
