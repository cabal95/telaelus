using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Sessions.Chat;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The chat at the bottom right, over the planet and space views alike: the log's latest lines on
/// one panel (fading out as a unit 10 s after the newest arrives), and while open the chat line with the completion list for
/// the word being typed above it. Enter sends, Escape closes, Tab completes, Up and Down step
/// through what was sent. A "Speed x4" note shows at the top center while the game runs at another
/// speed. See docs/blueprints/chat.md.
/// </summary>
public partial class ChatView : UiLayer
{
    /// <summary>The chat's width and its margin from the window's edges (UI units).</summary>
    private const float Width = 440f;
    private const float Margin = 16f;

    /// <summary>The panel shows this long (s) after its newest line, then fades out over <see cref="FadeSeconds"/>.</summary>
    private const double ShowSeconds = 10.0;
    private const double FadeSeconds = 1.0;

    /// <summary>Lines shown while the chat line is closed, and while it is open.</summary>
    private const int ShownClosed = 8;
    private const int ShownOpen = 12;

    /// <summary>Lines sent that Up and Down step through.</summary>
    private const int HistoryKept = 50;

    /// <summary>In space, how far above the window's bottom the chat sits, clear of the controls line (UI units).</summary>
    private const float SpaceBottom = 44f;

    private ChatCommands _chat = null!;
    private VBoxContainer _box = null!;
    private PanelContainer _logPanel = null!;
    private VBoxContainer _log = null!;
    private PanelContainer _hint = null!;
    private Label _choices = null!;
    private Label _usage = null!;
    private LineEdit _input = null!;
    private Label _speed = null!;
    private readonly List<Label> _lines = new();

    /// <summary>When the newest line arrived, on <see cref="_now"/>: the panel fades as a unit from it.</summary>
    private double _lastArrived = double.NegativeInfinity;

    /// <summary>Seconds of frames shown since the chat was made: the lines' clock, so they fade by the game's frames (a scenario's fixed ones included), not the wall clock.</summary>
    private double _now;
    private long _seenSeq;
    private readonly List<string> _history = new();
    private int _historyAt;
    private (string Base, IReadOnlyList<string> Choices, int At, string Text)? _cycle;

    public bool IsOpen => _input.Visible;

    /// <summary>The completion list shown now (empty while closed), for tests.</summary>
    public IReadOnlyList<string> Choices { get; private set; } = new List<string>();

    /// <summary>The chat line's text, for tests.</summary>
    public string Text => _input.Text;

    /// <summary>How many log lines the panel shows now, 0 once it has faded (for tests).</summary>
    public int LinesShown => _logPanel.Visible ? _lines.Count(l => l.Visible) : 0;

    public void Initialize(ChatCommands chat)
    {
        _chat = chat;
    }

    public override void _Ready()
    {
        base._Ready();
        Layer = 5;
        _box = new VBoxContainer
        {
            Name = "ChatBox",
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = -Width - Margin,
            OffsetRight = -Margin,
            OffsetBottom = -Margin,
            GrowVertical = Control.GrowDirection.Begin,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _box.AddThemeConstantOverride("separation", 4);
        Root.AddChild(_box);
        _log = new VBoxContainer
        {
            Name = "Log",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _log.AddThemeConstantOverride("separation", 2);
        _logPanel = new PanelContainer
        {
            Name = "LogPanel",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _logPanel.AddThemeStyleboxOverride("panel", UiTheme.PanelBox(6));
        _logPanel.AddChild(_log);
        _box.AddChild(_logPanel);
        _hint = new PanelContainer
        {
            Name = "Hint",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _hint.AddThemeStyleboxOverride("panel", UiTheme.PanelBox(6));
        var hint = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _hint.AddChild(hint);
        _choices = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.Text);
        _choices.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _usage = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.TextDim);
        _usage.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        hint.AddChild(_choices);
        hint.AddChild(_usage);
        _box.AddChild(_hint);
        _input = new LineEdit
        {
            Name = "Line",
            Visible = false,
            PlaceholderText = "Say something, or / for a command",
            MaxLength = 300
        };
        _input.TextChanged += _ => ShowChoices();
        _input.TextSubmitted += Submit;
        _box.AddChild(_input);
        _speed = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Warning);
        _speed.Visible = false;
        _speed.AnchorLeft = 0.5f;
        _speed.AnchorRight = 0.5f;
        _speed.OffsetLeft = -100f;
        _speed.OffsetRight = 100f;
        _speed.OffsetTop = TopBar.Height + UiTheme.Gap;
        _speed.HorizontalAlignment = HorizontalAlignment.Center;
        Root.AddChild(_speed);
    }

    /// <summary>Keeps the chat in the bottom-right corner; in space above the controls line.</summary>
    public void Place(bool inSpace)
    {
        _box.OffsetBottom = inSpace ? -SpaceBottom : -Margin;
    }

    /// <summary>Opens the chat line with some text typed (<c>/</c> for a command).</summary>
    public void Open(string text)
    {
        _input.Visible = true;
        _input.Text = text;
        _input.CaretColumn = text.Length;
        _input.GrabFocus();
        _historyAt = _history.Count;
        ShowChoices();
    }

    public void Close()
    {
        _input.Text = "";
        _input.Visible = false;
        _input.ReleaseFocus();
        _hint.Visible = false;
        Choices = new List<string>();
        _cycle = null;
    }

    /// <summary>Types a line into the chat line without sending it (opening it), as typing would; for scenarios.</summary>
    public void Type(string text)
    {
        Open(text);
    }

    /// <summary>Sends a line as the local player (a message, or a command and its reply) and closes the chat line.</summary>
    public void Submit(string text)
    {
        string line = text.Trim();
        if (line.Length > 0)
        {
            _history.Remove(line);
            _history.Add(line);
            if (_history.Count > HistoryKept)
            {
                _history.RemoveAt(0);
            }
            _chat.Send(ChatCommands.Player, line);
        }
        Close();
    }

    /// <summary>Shows "Speed x4" at the top right while the game runs at another speed than 1.</summary>
    public void ShowSpeed(float speed)
    {
        _speed.Visible = speed != 1f;
        _speed.Text = $"Speed x{speed:0.##}";
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsOpen || @event is not InputEventKey { Pressed: true } key)
        {
            return;
        }
        switch (key.PhysicalKeycode)
        {
            case Key.Escape:
                Close();
                break;
            case Key.Tab:
                Complete();
                break;
            case Key.Up:
                StepHistory(-1);
                break;
            case Key.Down:
                StepHistory(1);
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        foreach (ChatLine line in _chat.Log.Lines.Where(l => l.Seq > _seenSeq))
        {
            AddLine(line);
            _seenSeq = line.Seq;
        }
        _now += delta;
        int shown = IsOpen ? ShownOpen : ShownClosed;
        for (int i = 0; i < _lines.Count; i++)
        {
            _lines[i].Visible = i >= _lines.Count - shown;
        }
        double age = _now - _lastArrived;
        float strength = IsOpen ? 1f : (float)Mathf.Clamp(1.0 - (age - ShowSeconds) / FadeSeconds, 0.0, 1.0);
        _logPanel.Visible = _lines.Count > 0 && strength > 0f;
        _logPanel.Modulate = new Color(1f, 1f, 1f, strength);
    }

    private void AddLine(ChatLine line)
    {
        (string text, Color color) = line.Kind switch
        {
            ChatKind.Message => ($"{line.Sender}: {line.Text}", UiTheme.Text),
            ChatKind.Command => (line.Text, UiTheme.TextDim),
            ChatKind.Reply => (line.Text, UiTheme.Accent),
            _ => (line.Text, UiTheme.Short)
        };
        if (line.Kind != ChatKind.Message)
        {
            GD.Print($"[chat] {line.Sender} {line.Kind}: {line.Text}");
        }
        Label label = UiTheme.MakeLabel(text, UiTheme.SmallSize, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _log.AddChild(label);
        _lines.Add(label);
        _lastArrived = _now;
        while (_lines.Count > ShownOpen)
        {
            _lines[0].QueueFree();
            _lines.RemoveAt(0);
        }
    }

    private void ShowChoices()
    {
        _cycle = null;
        ChatCompletion completion = _chat.Complete(_input.Text);
        Choices = completion.Choices;
        _choices.Text = string.Join("   ", completion.Choices);
        _choices.Visible = completion.Choices.Count > 0;
        _usage.Text = completion.Usage ?? "";
        _usage.Visible = completion.Usage is not null;
        _hint.Visible = _choices.Visible || _usage.Visible;
    }

    /// <summary>Tab: takes the first choice for the word being typed; pressed again, the next.</summary>
    private void Complete()
    {
        if (_cycle is not { } cycle || cycle.Text != _input.Text)
        {
            ChatCompletion completion = _chat.Complete(_input.Text);
            if (completion.Choices.Count == 0)
            {
                return;
            }
            cycle = (_input.Text[..completion.WordStart], completion.Choices, -1, "");
        }
        int at = (cycle.At + 1) % cycle.Choices.Count;
        string text = cycle.Base + cycle.Choices[at];
        _input.Text = text;
        _input.CaretColumn = text.Length;
        _cycle = (cycle.Base, cycle.Choices, at, text);
        _choices.Text = string.Join("   ", cycle.Choices.Select((c, i) => i == at ? $"[{c}]" : c));
    }

    private void StepHistory(int step)
    {
        if (_history.Count == 0)
        {
            return;
        }
        _historyAt = Mathf.Clamp(_historyAt + step, 0, _history.Count);
        string text = _historyAt < _history.Count ? _history[_historyAt] : "";
        _input.Text = text;
        _input.CaretColumn = text.Length;
        ShowChoices();
    }
}
