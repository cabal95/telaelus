using Godot;

namespace Telaelus.Presentation.Space;

/// <summary>A black cover over the whole window that fades away, for the cut between the planet and space.</summary>
public partial class ScreenFade : CanvasLayer
{
    private const float Seconds = 0.6f;

    private ColorRect _cover = null!;
    private float _left;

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

    /// <summary>Covers the window in black and fades it away.</summary>
    public void FadeFromBlack()
    {
        _left = Seconds;
        _cover.Visible = true;
        _cover.Modulate = Colors.White;
    }

    public override void _Process(double delta)
    {
        if (!_cover.Visible)
        {
            return;
        }
        _left -= (float)delta;
        _cover.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(_left / Seconds, 0f, 1f));
        _cover.Visible = _left > 0f;
    }
}
