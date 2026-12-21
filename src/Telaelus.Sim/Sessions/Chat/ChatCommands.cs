using System;
using System.Collections.Generic;
using System.Linq;

namespace Telaelus.Sim.Sessions.Chat;

/// <summary>The completion list for a partly typed command: the choices for the word being typed, the command's usage, and where that word starts in the line.</summary>
public sealed record ChatCompletion(IReadOnlyList<string> Choices, string? Usage, int WordStart);

/// <summary>
/// The chat: its log, and the runner for lines that start with <c>/</c>. A command is looked up by
/// name, refused for a sender who is not an admin when it is an admin command, and run against the
/// session; its reply (or why it did nothing) joins the log. See docs/blueprints/chat.md.
/// </summary>
public sealed class ChatCommands
{
    /// <summary>The local player's name in the log.</summary>
    public const string Player = "You";

    private readonly Session _session;
    private readonly List<ChatCommand> _commands;

    public ChatCommands(Session session)
    {
        _session = session;
        _commands = ResourceCommands.All()
            .Concat(ShipCommands.All())
            .Concat(SpaceAiCommands.All())
            .Concat(PlanetCommands.All())
            .Concat(TimeCommands.All())
            .Append(new ChatCommand("help", "/help [command]", "Lists the commands, or shows one command's usage.",
                (_, _, at) => at == 0 ? _commands!.Select(c => c.Name) : Array.Empty<string>(),
                (_, args) => Help(args),
                Admin: false))
            .ToList();
    }

    public ChatLog Log { get; } = new();

    /// <summary>The game's view, for the commands that need it; null without one.</summary>
    public IChatHost? Host { get; set; }

    public IReadOnlyList<ChatCommand> All => _commands;

    /// <summary>Sends a line: a plain message joins the log; a command runs, and its reply joins the log after it.</summary>
    public void Send(string sender, string text)
    {
        string line = text.Trim();
        if (line.Length == 0)
        {
            return;
        }
        double time = _session.Ticks * Session.TickSeconds;
        if (line[0] != '/')
        {
            Log.Add(time, sender, ChatKind.Message, line);
            return;
        }
        Log.Add(time, sender, ChatKind.Command, line);
        try
        {
            Log.Add(time, sender, ChatKind.Reply, Run(sender, line));
        }
        catch (Exception error) when (error is ChatError or InvalidOperationException or ArgumentException)
        {
            Log.Add(time, sender, ChatKind.Error, error.Message);
        }
    }

    private string Run(string sender, string line)
    {
        string[] words = line[1..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            throw new ChatError("Type a command after /. /help lists them.");
        }
        string name = words[0].ToLowerInvariant();
        ChatCommand command = _commands.FirstOrDefault(c => c.Name == name)
            ?? throw new ChatError($"No command /{name}.{ChatNames.Suggest(_commands.Select(c => c.Name), name)} /help lists them.");
        if (command.Admin && !_session.IsAdmin(sender))
        {
            throw new ChatError($"Only an admin can use /{command.Name}.");
        }
        string reply = command.Run(new ChatContext(_session, Host), words[1..]);
        if (command.Admin)
        {
            _session.AdminCommandsUsed++;
        }
        return reply;
    }

    /// <summary>The completion list for a line being typed (none for a plain message).</summary>
    public ChatCompletion Complete(string line)
    {
        if (!line.StartsWith('/'))
        {
            return new ChatCompletion(Array.Empty<string>(), null, line.Length);
        }
        string[] words = line[1..].Split(' ');
        int at = words.Length - 1;
        string typed = words[at];
        int start = line.Length - typed.Length;
        if (at == 0)
        {
            IReadOnlyList<string> names = ChatNames.Complete(_commands.Select(c => c.Name), typed);
            ChatCommand? first = names.Count > 0 ? _commands.First(c => c.Name == names[0]) : null;
            return new ChatCompletion(names, first?.Usage, start);
        }
        ChatCommand? command = _commands.FirstOrDefault(c => c.Name == words[0].ToLowerInvariant());
        if (command is null)
        {
            return new ChatCompletion(Array.Empty<string>(), null, start);
        }
        string[] before = words[1..at];
        IEnumerable<string> choices = command.Choices(new ChatContext(_session, Host), before, at - 1);
        return new ChatCompletion(ChatNames.Complete(choices, typed), command.Usage, start);
    }

    private string Help(IReadOnlyList<string> args)
    {
        if (args.Count == 0)
        {
            return "Commands: " + string.Join(", ", _commands.Select(c => "/" + c.Name)) + ". /help <command> shows one.";
        }
        string name = args[0].TrimStart('/').ToLowerInvariant();
        ChatCommand command = _commands.FirstOrDefault(c => c.Name == name)
            ?? throw new ChatError($"No command /{name}.{ChatNames.Suggest(_commands.Select(c => c.Name), name)}");
        return $"{command.Usage}: {command.Help}";
    }
}
