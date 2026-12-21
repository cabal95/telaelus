using Godot;
using Telaelus.Presentation.Ui;

namespace Telaelus.Presentation.Space;

/// <summary>
/// The stick's cue round the reticle (Stick mode): a dim ring at full deflection, a fainter ring for
/// the centering zone, and the pointer at the stick's place. Outside the zone the pointer is an
/// accent chevron pointing away from the center with a faint line to it; inside it is a dim dot.
/// </summary>
public partial class StickCue : Control
{
    /// <summary>The full deflection ring's radius, a share of the screen's height.</summary>
    public const float RadiusShare = 0.18f;

    private Vector2 _point;
    private float _zone;
    private bool _inZone;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>Shows the stick's point and zone, centered on <paramref name="center"/>, the ring sized to the screen's height.</summary>
    public void ShowStick(FlightStick stick, Vector2 center, float screenHeight)
    {
        Visible = true;
        Position = center;
        Scale = Vector2.One * (screenHeight * RadiusShare);
        _point = stick.Point;
        _zone = stick.Settings.StickCenterZone;
        _inZone = stick.InZone;
        QueueRedraw();
    }

    public override void _Draw()
    {
        // Drawn in units of the ring's radius (the node's scale), so a pixel is 1 / Scale.X.
        float pixel = 1f / Mathf.Max(Scale.X, 1f);
        Color dim = UiTheme.TextDim with
        {
            A = 0.55f
        };
        Color faint = UiTheme.TextDim with
        {
            A = 0.3f
        };
        DrawArc(Vector2.Zero, 1f, 0f, Mathf.Tau, 96, dim, 1.5f * pixel, true);
        if (_zone > 0f)
        {
            DrawArc(Vector2.Zero, _zone, 0f, Mathf.Tau, 48, faint, 1f * pixel, true);
        }
        if (_inZone)
        {
            DrawCircle(_point, 3f * pixel, dim);
            return;
        }
        Color line = UiTheme.Accent with
        {
            A = 0.35f
        };
        DrawLine(Vector2.Zero, _point, line, 1.5f * pixel, true);
        Vector2 along = _point.Normalized();
        Vector2 across = new(-along.Y, along.X);
        float size = 9f * pixel;
        Vector2 tip = _point + along * size;
        DrawPolygon(new[]
        {
            tip,
            _point - along * size * 0.6f + across * size,
            _point - along * size * 0.1f,
            _point - along * size * 0.6f - across * size
        }, new[]
        {
            UiTheme.Accent
        });
    }
}
