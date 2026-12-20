using Godot;
using Telaelus.Presentation.Ui;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation.Space;

/// <summary>
/// The flight overlay: a reticle at the center, and along the bottom (over the cockpit's console)
/// the speed, the throttle as a bar with the target marked, the altitude above the planet's surface,
/// "L: Land" in the landing zone, and the controls.
/// </summary>
public partial class FlightHud : UiLayer
{
    private const float BarWidth = 220f;
    private const float BarHeight = 10f;

    private Label _speed = null!;
    private Label _altitude = null!;
    private Label _land = null!;
    private Label _controls = null!;
    private Label _reticle = null!;
    private ColorRect _bar = null!;
    private ColorRect _fill = null!;
    private ColorRect _target = null!;

    public override void _Ready()
    {
        base._Ready();
        Layer = 5;
        _reticle = UiTheme.MakeLabel("+", UiTheme.TitleSize, UiTheme.Text);
        _speed = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Text);
        _altitude = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Text);
        _land = UiTheme.MakeLabel("L: Land", UiTheme.TitleSize, UiTheme.Accent);
        _controls = UiTheme.MakeLabel(
            "W/S throttle   X stop   A/D strafe   Space/C up and down   Mouse turn   Q/E roll   V view   Esc menu",
            UiTheme.SmallSize, UiTheme.TextDim);
        _bar = new ColorRect
        {
            Color = UiTheme.Cell,
            Size = new Vector2(BarWidth, BarHeight)
        };
        _fill = new ColorRect
        {
            Color = UiTheme.Good,
            Size = new Vector2(0f, BarHeight)
        };
        _target = new ColorRect
        {
            Color = UiTheme.Accent,
            Size = new Vector2(3f, BarHeight + 8f)
        };
        foreach (Control control in new Control[] { _reticle, _speed, _altitude, _land, _controls, _bar })
        {
            control.MouseFilter = Control.MouseFilterEnum.Ignore;
            if (control is Label label)
            {
                // The HUD sits over whatever is outside (the planet, the sun's disc), so its text
                // carries a dark outline, as the debug overlay's does.
                label.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.06f, 0.05f));
                label.AddThemeConstantOverride("outline_size", 5);
            }
            Root.AddChild(control);
        }
        _bar.AddChild(_fill);
        _bar.AddChild(_target);
    }

    /// <summary>Updates the readouts from the system's ship.</summary>
    public void Refresh(StarSystem system)
    {
        if (system.Ship is not Ship ship)
        {
            return;
        }
        Vector2 size = UiSize;
        float bottom = size.Y - 24f;
        Place(_controls, size.X / 2f, bottom);
        Place(_land, size.X / 2f, bottom - 120f);
        _land.Visible = system.InLandingZone;

        _speed.Text = $"Speed {ship.Velocity.Length():F0} m/s";
        double altitude = system.Altitude;
        _altitude.Text = altitude >= 10_000 ? $"Altitude {altitude / 1000:F0} km" : altitude >= 1_000 ? $"Altitude {altitude / 1000:F1} km" : $"Altitude {altitude:F0} m";
        Place(_speed, size.X / 2f - BarWidth / 2f - 90f, bottom - 60f);
        Place(_altitude, size.X / 2f + BarWidth / 2f + 90f, bottom - 60f);
        _bar.Position = new Vector2(size.X / 2f - BarWidth / 2f, bottom - 64f);
        float top = ship.Def.TopSpeed;
        _fill.Size = new Vector2(BarWidth * Mathf.Clamp(Mathf.Max(ship.ForwardSpeed, 0f) / top, 0f, 1f), BarHeight);
        _target.Position = new Vector2(BarWidth * Mathf.Clamp(ship.Throttle / top, 0f, 1f) - 1.5f, -4f);
        Place(_reticle, size.X / 2f, size.Y / 2f + 10f);
    }

    /// <summary>Centers a label on a point (its baseline near y).</summary>
    private static void Place(Label label, float x, float y)
    {
        Vector2 min = label.GetCombinedMinimumSize();
        label.Position = new Vector2(x - min.X / 2f, y - min.Y);
    }
}
