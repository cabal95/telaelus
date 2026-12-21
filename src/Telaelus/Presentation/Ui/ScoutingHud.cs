using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Sessions;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The scouting line, shown while the player scouts a planet with no base: "Scouting III" over the
/// keys, "L: Leave orbit   B: Deploy Outpost Kit" (the B part dim, "B: needs an Outpost Kit in the
/// hold", with none aboard), centered near the bottom of the screen. It never takes the mouse.
/// </summary>
public partial class ScoutingHud : HudOverlay
{
    private Session _session = null!;
    private VBoxContainer _box = null!;
    private Label _title = null!;
    private Label _leave = null!;
    private Label _deploy = null!;

    /// <summary>The title as shown ("Scouting III"), or null when hidden (for the snapshot).</summary>
    public string? Title => _box.Visible ? _title.Text : null;

    /// <summary>The deploy key's text as shown, or null when hidden.</summary>
    public string? DeployText => _box.Visible ? _deploy.Text : null;

    public void Initialize(Session session)
    {
        _session = session;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _box = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _box.AddThemeConstantOverride("separation", 4);
        AddChild(_box);
        _title = UiTheme.MakeLabel("Scouting", UiTheme.TitleSize, UiTheme.Accent);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _box.AddChild(_title);
        var keys = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        keys.AddThemeConstantOverride("separation", 24);
        _box.AddChild(keys);
        _leave = UiTheme.MakeLabel("L: Leave orbit", UiTheme.BodySize);
        keys.AddChild(_leave);
        _deploy = UiTheme.MakeLabel("B: Deploy Outpost Kit", UiTheme.BodySize);
        keys.AddChild(_deploy);
    }

    public override void Refresh(Simulation sim, Vector2 uiSize)
    {
        _box.Visible = _session.Scouting;
        if (!_box.Visible)
        {
            return;
        }
        _title.Text = $"Scouting {_session.System.Layout.PlanetBodies[_session.Current].Name}";
        bool kit = _session.HasOutpostKit;
        string build = InputActions.Label(InputActions.BuildMenu);
        _deploy.Text = kit ? $"{build}: Deploy Outpost Kit" : $"{build}: needs an Outpost Kit in the hold";
        _deploy.AddThemeColorOverride("font_color", kit ? UiTheme.Text : UiTheme.TextDim);
        _box.Size = Vector2.Zero;
        Vector2 size = _box.GetCombinedMinimumSize();
        _box.Position = new Vector2(Mathf.Floor((uiSize.X - size.X) * 0.5f), uiSize.Y - size.Y - 3f * UiTheme.Gap);
    }
}
