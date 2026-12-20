using Godot;

namespace Telaelus.Presentation.Space;

/// <summary>A black cover over the whole window that fades away, for the cut between the planet and space.</summary>
public partial class ScreenFade : CanvasLayer
{
    private const float Seconds = 0.6f;

    private ColorRect _cover = null!;
    private float _left;
    private bool _holding;

    public override void _Ready()
    {
        Layer = 90;
        _cover = new ColorRect
        {
            Color = Colors.Black,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _cover.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_cover);
    }

    /// <summary>Whether the cover shows (held, or still fading).</summary>
    public bool Covering => _cover.Visible;

    /// <summary>Covers the window in black and keeps it covered until <see cref="FadeFromBlack"/> or <see cref="Release"/>.</summary>
    public void Hold()
    {
        _holding = true;
        _cover.Visible = true;
        _cover.Modulate = Colors.White;
    }

    /// <summary>Takes the cover away at once (something else, a loading screen, now covers the window).</summary>
    public void Release()
    {
        _holding = false;
        _cover.Visible = false;
    }

    /// <summary>Covers the window in black and fades it away.</summary>
    public void FadeFromBlack()
    {
        _holding = false;
        _left = Seconds;
        _cover.Visible = true;
        _cover.Modulate = Colors.White;
    }

    public override void _Process(double delta)
    {
        if (!_cover.Visible || _holding)
        {
            return;
        }
        _left -= (float)delta;
        _cover.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(_left / Seconds, 0f, 1f));
        _cover.Visible = _left > 0f;
    }
}
