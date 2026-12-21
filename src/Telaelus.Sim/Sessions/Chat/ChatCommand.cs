using System;
using System.Collections.Generic;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Sim.Sessions.Chat;

/// <summary>
/// A chat command: its name (typed after <c>/</c>), its usage line, a line of help, what may come
/// in each place after the name (for the completion list), and what it does. <see cref="Run"/>
/// returns the reply, or throws <see cref="ChatError"/> with the reason it did nothing.
/// </summary>
public sealed record ChatCommand(
    string Name,
    string Usage,
    string Help,
    Func<ChatContext, IReadOnlyList<string>, int, IEnumerable<string>> Choices,
    Func<ChatContext, IReadOnlyList<string>, string> Run,
    bool Admin = true);

/// <summary>What a command runs against: the session, and the game's view for the commands that need it (null without one, as in the sim's tests).</summary>
public sealed record ChatContext(Session Session, IChatHost? Host)
{
    /// <summary>The view, or a refusal for a command that needs it.</summary>
    public IChatHost View => Host ?? throw new ChatError("This command needs the game's view.");
}

/// <summary>A command that did nothing, and why (its reply in the error color).</summary>
public sealed class ChatError : Exception
{
    public ChatError(string message) : base(message)
    {
    }
}

/// <summary>What the game's view does for commands that reach past the sim: the build pointer, riding along, and how fast the game runs.</summary>
public interface IChatHost
{
    /// <summary>The fine cell under the build pointer on the planet, or null off the map.</summary>
    (int X, int Z)? PointerCell { get; }

    /// <summary>Where the build tool would place a building under the pointer (its anchor and facing), or null.</summary>
    (int X, int Z, Facing Facing)? BuildAnchor(BuildingType type);

    /// <summary>Rides along with the AI ship of that target id, or the nearest in range with none; false when there is none.</summary>
    bool RideWith(int? targetId);

    /// <summary>How many times as fast as normal the game runs (1 normally).</summary>
    float Speed { get; set; }
}
