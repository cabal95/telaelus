using Godot;
using Telaelus.Presentation.Ui;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Sessions.Chat;

namespace Telaelus.Presentation;

/// <summary>
/// The chat's part of the game root: Enter or <c>/</c> opens the chat line, and the root is the
/// view the admin commands reach through (<see cref="IChatHost"/>: the build pointer, riding
/// along, and the game's speed). See docs/blueprints/chat.md.
/// </summary>
public partial class GameRoot : IChatHost
{
    private ChatView _chat = null!;

    /// <summary>The chat line and log, for scenarios.</summary>
    public ChatView Chat => _chat;

    private void BuildChat()
    {
        _chat = new ChatView
        {
            Name = "Chat"
        };
        AddChild(_chat);
        _chat.Initialize(_session.Chat);
        _session.Chat.Host = this;
    }

    /// <summary>Enter opens the chat line, and <c>/</c> opens it with the slash typed, unless a modal is up or the game is stood still; true when it opened.</summary>
    private bool OpenChat(InputEvent @event)
    {
        if (_chat.IsOpen || _dialogs.CapturesWorldInput || _dialogs.Current?.PausesGame == true
            || @event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return false;
        }
        if (key.PhysicalKeycode is Key.Enter or Key.KpEnter)
        {
            _chat.Open("");
            return true;
        }
        if (key.PhysicalKeycode is Key.Slash or Key.KpDivide)
        {
            _chat.Open("/");
            return true;
        }
        return false;
    }

    (int X, int Z)? IChatHost.PointerCell => _buildController.GroundCell();

    (int X, int Z, Facing Facing)? IChatHost.BuildAnchor(BuildingType type) => _buildController.AnchorFor(type);

    bool IChatHost.RideWith(int? targetId) => RideWith(targetId);

    float IChatHost.Speed
    {
        get => (float)_clock.Speed;
        set
        {
            _clock.Speed = value;
            _chat.ShowSpeed(value);
        }
    }
}
