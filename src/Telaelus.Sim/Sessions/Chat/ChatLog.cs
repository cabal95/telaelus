using System.Collections.Generic;

namespace Telaelus.Sim.Sessions.Chat;

/// <summary>What a chat line is: a message someone sent, a command they ran, or a command's reply.</summary>
public enum ChatKind
{
    Message,
    Command,
    Reply,
    Error
}

/// <summary>One line of chat: a rising sequence number, the game time it arrived, who sent it, its kind, and its text.</summary>
public sealed record ChatLine(long Seq, double Time, string Sender, ChatKind Kind, string Text);

/// <summary>The chat's lines this session, oldest first, the latest <see cref="Kept"/> of them (not saved).</summary>
public sealed class ChatLog
{
    public const int Kept = 100;

    private readonly List<ChatLine> _lines = new();
    private long _seq;

    public IReadOnlyList<ChatLine> Lines => _lines;

    public ChatLine Add(double time, string sender, ChatKind kind, string text)
    {
        var line = new ChatLine(++_seq, time, sender, kind, text);
        _lines.Add(line);
        if (_lines.Count > Kept)
        {
            _lines.RemoveRange(0, _lines.Count - Kept);
        }
        return line;
    }
}
