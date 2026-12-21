using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Sessions.Chat;

/// <summary>
/// <c>/give</c> and <c>/take</c>: resources into or out of the base's storage on a planet, or the
/// ship's hold in space, never past the storage limit. The groups <c>raw</c> and <c>all</c> leave
/// out what shares the Cargo pool, which has no single room to fill.
/// </summary>
internal static class ResourceCommands
{
    private const string GiveUsage = "/give <resource|raw|all> <amount|max>";
    private const string TakeUsage = "/take <resource|raw|all> <amount|all>";

    /// <summary>What <c>max</c> gives of a resource storage holds without limit.</summary>
    public const float UnlimitedMax = 1_000f;

    public static readonly IReadOnlyList<(string Name, ResourceType Value)> Names =
        Enum.GetValues<ResourceType>().Select(t => (ChatNames.Of(ResourceDefs.For(t).Name), t)).ToList();

    private static readonly string[] Groups = { "raw", "all" };

    public static IEnumerable<ChatCommand> All()
    {
        yield return new ChatCommand("give", GiveUsage,
            "Puts resources in the base's storage (on a planet) or the ship's hold (in space), up to the room there.",
            (_, _, at) => Choices(at, "max"), Give);
        yield return new ChatCommand("take", TakeUsage,
            "Takes resources out of the base's storage (on a planet) or the ship's hold (in space).",
            (_, _, at) => Choices(at, "all"), Take);
    }

    private static IEnumerable<string> Choices(int at, string most) => at switch
    {
        0 => Groups.Concat(Names.Select(n => n.Name)),
        1 => new[] { most },
        _ => Array.Empty<string>()
    };

    /// <summary>The resources a word names: one resource, or a group's.</summary>
    private static IReadOnlyList<ResourceType> Of(string word)
    {
        return word.ToLowerInvariant() switch
        {
            "raw" => Enum.GetValues<ResourceType>().Where(t => ResourceDefs.For(t).Kind != ResourceKind.Refined).ToList(),
            "all" => Enum.GetValues<ResourceType>().Where(t => ResourceDefs.For(t).Storage.Class != StorageClass.Cargo).ToList(),
            _ => new[] { ChatArgs.Named(Names, word, "resource") }
        };
    }

    private static string Give(ChatContext context, IReadOnlyList<string> args)
    {
        IReadOnlyList<ResourceType> types = Of(ChatArgs.Required(args, 0, GiveUsage));
        float? amount = ChatArgs.NumberOrMax(ChatArgs.Required(args, 1, GiveUsage), GiveUsage);
        Store store = Store.For(context.Session);
        var given = new List<(ResourceType Type, float Amount, bool Short)>();
        foreach (ResourceType type in types)
        {
            float room = store.RoomFor(type);
            float want = amount ?? (float.IsPositiveInfinity(room) ? UnlimitedMax : room);
            float give = MathF.Min(want, room);
            if (give > 0f)
            {
                store.Add(type, give);
            }
            given.Add((type, give, give < want));
        }
        if (types.Count == 1)
        {
            (ResourceType type, float gave, bool cut) = given[0];
            if (gave <= 0f)
            {
                throw new ChatError($"No room for {ResourceDefs.For(type).Name} in {store.Name}.");
            }
            return $"Gave {ChatArgs.Amount(gave)} {ResourceDefs.For(type).Name}" + (cut ? $" ({store.Name} full)." : ".");
        }
        int kinds = given.Count(g => g.Amount > 0f);
        int full = given.Count(g => g.Short);
        if (kinds == 0)
        {
            throw new ChatError($"No room for any of them in {store.Name}.");
        }
        return $"Gave {kinds} resources, {ChatArgs.Amount(given.Sum(g => g.Amount))} in all" + (full > 0 ? $" ({full} short of room)." : ".");
    }

    private static string Take(ChatContext context, IReadOnlyList<string> args)
    {
        IReadOnlyList<ResourceType> types = Of(ChatArgs.Required(args, 0, TakeUsage));
        float? amount = ChatArgs.NumberOrMax(ChatArgs.Required(args, 1, TakeUsage), TakeUsage, "all");
        Store store = Store.For(context.Session);
        float total = 0f;
        int kinds = 0;
        foreach (ResourceType type in types)
        {
            float taken = store.Take(type, amount ?? float.PositiveInfinity);
            total += taken;
            kinds += taken > 0f ? 1 : 0;
        }
        if (kinds == 0)
        {
            throw new ChatError(types.Count == 1 ? $"No {ResourceDefs.For(types[0]).Name} in {store.Name}." : $"None of them in {store.Name}.");
        }
        return types.Count == 1
            ? $"Took {ChatArgs.Amount(total)} {ResourceDefs.For(types[0]).Name}."
            : $"Took {kinds} resources, {ChatArgs.Amount(total)} in all.";
    }

    /// <summary>Where resources go: the base's storage on a planet, the ship's hold in space.</summary>
    private sealed record Store(string Name, Func<ResourceType, float> RoomFor, Action<ResourceType, float> Add, Func<ResourceType, float, float> Take)
    {
        public static Store For(Session session)
        {
            if (session.Location == Location.Space)
            {
                return new Store("the hold", session.Hold.RoomFor, session.Hold.Add, session.Hold.Take);
            }
            Planets.Simulation planet = session.Planet;
            return new Store("storage", planet.RoomFor, planet.Debug.SeedStockpile, planet.Debug.TakeFromStockpile);
        }
    }
}
