using Godot;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// An icon toggle (ui-style.md): one flat icon button with two looks, for a binary that acts on the
/// thing itself, as a building's on/off power symbol. The icon is <see cref="OnColor"/> while on
/// and <c>TextDim</c> while off (<see cref="OffHoverColor"/> under the mouse), and may lean by
/// <see cref="OffTilt"/> while off; hover draws the <c>Accent</c> outline, and the tooltip says the
/// state and what a click does (<see cref="DisabledTip"/> while disabled). <see cref="On"/> only
/// shows the state; the owner acts on <see cref="BaseButton.Pressed"/>.
/// </summary>
public partial class IconToggle : Button
{
    public const float IconSize = 20f;

    private readonly DialogHost _host;
    private readonly string _tipOn;
    private readonly string _tipOff;
    private bool _on;
    private bool _hovered;
    private Texture2D? _picture;

    public IconToggle(DialogHost host, string tipOn, string tipOff, float iconSize = IconSize)
    {
        _host = host;
        _tipOn = tipOn;
        _tipOff = tipOff;
        FocusMode = FocusModeEnum.None;
        CustomMinimumSize = new Vector2(iconSize + 4f, iconSize + 4f);
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        SizeFlagsVertical = SizeFlags.ShrinkBegin;
        StyleBoxFlat flat = UiTheme.Box(Colors.Transparent, UiTheme.CellRadius, padding: 2);
        StyleBoxFlat hover = UiTheme.Box(UiTheme.CellHover, UiTheme.CellRadius, UiTheme.Accent, UiTheme.OutlineWidth, 2);
        AddThemeStyleboxOverride("normal", flat);
        AddThemeStyleboxOverride("hover", hover);
        AddThemeStyleboxOverride("pressed", flat);
        AddThemeStyleboxOverride("hover_pressed", hover);
        AddThemeStyleboxOverride("disabled", flat);
        MouseEntered += () =>
        {
            _hovered = true;
            QueueRedraw();
            ShowTip();
        };
        MouseExited += () =>
        {
            _hovered = false;
            QueueRedraw();
            _host.HideHover(this);
        };
    }

    /// <summary>The icon, drawn centered in the button.</summary>
    public Texture2D? Picture
    {
        get => _picture;
        set
        {
            _picture = value;
            QueueRedraw();
        }
    }

    /// <summary>The icon's color while on.</summary>
    public Color OnColor { get; init; } = UiTheme.Good;

    /// <summary>The icon's color while off and under the mouse.</summary>
    public Color OffHoverColor { get; init; } = UiTheme.TextDim;

    /// <summary>How far the icon leans while off, in radians (clockwise).</summary>
    public float OffTilt { get; init; }

    /// <summary>The tooltip while disabled; null keeps the state's tooltip.</summary>
    public string? DisabledTip { get; set; }

    /// <summary>Whether it shows on. Setting it never raises <see cref="BaseButton.Pressed"/>.</summary>
    public bool On
    {
        get => _on;
        set
        {
            if (_on == value)
            {
                return;
            }
            _on = value;
            QueueRedraw();
            if (_hovered)
            {
                ShowTip();
            }
        }
    }

    /// <summary>The tooltip as shown for the current state.</summary>
    public string Tip => Disabled && DisabledTip is not null ? DisabledTip : _on ? _tipOn : _tipOff;

    public override void _Draw()
    {
        if (_picture is null)
        {
            return;
        }
        Color color = _on ? OnColor : _hovered && !Disabled ? OffHoverColor : UiTheme.TextDim;
        if (Disabled)
        {
            color.A *= 0.5f;
        }
        float side = Mathf.Min(Size.X, Size.Y) - 4f;
        DrawSetTransform(Size / 2f, _on ? 0f : OffTilt, Vector2.One);
        DrawTextureRect(_picture, new Rect2(-side / 2f, -side / 2f, side, side), false, color);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void ShowTip()
    {
        _host.ShowHover(this, new[] { new TipLine(Tip) });
    }
}
