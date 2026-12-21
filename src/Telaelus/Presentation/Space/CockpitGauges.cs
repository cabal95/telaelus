using Godot;
using Telaelus.Presentation.Ui;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation.Space;

/// <summary>
/// The Fuel and Hull gauges on the cockpit console: the left screen shows Fuel and the right screen
/// Hull, each a name, its number, and a fill bar over the screen's glowing band (the model's
/// `scout_cockpit`, ship_gen.py). Children of the cockpit, so they move with the pilot's view; the
/// flight HUD shows the same gauges in the outside view instead.
/// </summary>
public partial class CockpitGauges : Node3D
{
    // The console's top face, as ship_gen.py builds it: from (y -0.32, z -0.6) at t = 0 to
    // (y -0.2, z -1.0) at t = 1, the screens raised 0.006 along its normal.
    private const float NearTop = -0.32f;
    private const float FarTop = -0.2f;
    private const float NearZ = -0.6f;
    private const float FarZ = -1.0f;

    // The outer screens: x 0.2 to 0.55 either side, t 0.15 to 0.85; the band at t 0.30 to 0.47,
    // 0.05 in from each side.
    private const float ScreenX = 0.375f;
    private const float BandWidth = 0.25f;
    private const float BandFrom = 0.30f;
    private const float BandTo = 0.47f;

    private static readonly Color Track = new(0.05f, 0.07f, 0.08f);

    private readonly Gauge _fuel;
    private readonly Gauge _hull;

    public CockpitGauges()
    {
        Name = "Gauges";
        _fuel = new Gauge(this, -ScreenX, "FUEL");
        _hull = new Gauge(this, ScreenX, "HULL");
    }

    /// <summary>The Fuel screen's number as shown ("214 / 300"), for the snapshot.</summary>
    public string FuelText => _fuel.Number.Text;

    /// <summary>The Hull screen's number as shown ("35 / 100"), for the snapshot.</summary>
    public string HullText => _hull.Number.Text;

    /// <summary>Shows the system's tank and hull: the bar in the warning color under 20% fuel or 25% hull, as the HUD's.</summary>
    public void Refresh(StarSystem system, ShipDef def)
    {
        _fuel.Show(system.Fuel / def.FuelCapacity, $"{Mathf.FloorToInt(system.Fuel + 1e-4f)} / {def.FuelCapacity:0}", 0.2f);
        _hull.Show(system.Hull / def.Hull, $"{Mathf.CeilToInt(system.Hull - 1e-4f)} / {def.Hull:0}", 0.25f);
    }

    /// <summary>
    /// A point on the console's top face, at x across and t from near (0) to far (1), raised along
    /// its normal past the screen (itself 0.006 up).
    /// </summary>
    private static Vector3 OnTop(float x, float t, float lift)
    {
        return new Vector3(x, NearTop + (FarTop - NearTop) * t, NearZ + (FarZ - NearZ) * t) + FaceBasis().Z * (0.006f + lift);
    }

    /// <summary>The face's frame: x across, y up the slope (away from the pilot), z out of the face.</summary>
    private static Basis FaceBasis()
    {
        Vector3 up = new Vector3(0f, FarTop - NearTop, FarZ - NearZ).Normalized();
        Vector3 across = Vector3.Right;
        return new Basis(across, up, across.Cross(up));
    }

    private static MeshInstance3D Quad(Node3D parent, Vector3 at, Vector2 size, Color color)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = color
        };
        var quad = new MeshInstance3D
        {
            Mesh = new QuadMesh
            {
                Size = size
            },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Transform = new Transform3D(FaceBasis(), at)
        };
        parent.AddChild(quad);
        return quad;
    }

    private static Label3D Text(Node3D parent, Vector3 at, string text, int fontSize, Color color)
    {
        var label = new Label3D
        {
            Text = text,
            FontSize = fontSize,
            PixelSize = 0.0005f,
            OutlineSize = 0,
            Modulate = color,
            Shaded = false,
            DoubleSided = false,
            Transform = new Transform3D(FaceBasis(), at)
        };
        parent.AddChild(label);
        return label;
    }

    /// <summary>One screen's gauge: its name, its number, and the bar.</summary>
    private sealed class Gauge
    {
        private readonly MeshInstance3D _fill;
        private readonly StandardMaterial3D _fillMaterial;
        private readonly float _left;

        public Label3D Number { get; }

        public Gauge(Node3D parent, float x, string name)
        {
            float height = (BandTo - BandFrom) * new Vector2(FarTop - NearTop, FarZ - NearZ).Length();
            float bandT = (BandFrom + BandTo) / 2f;
            _left = x - BandWidth / 2f;
            Quad(parent, OnTop(x, bandT, 0.004f), new Vector2(BandWidth, height), Track);
            _fill = Quad(parent, OnTop(x, bandT, 0.006f), new Vector2(BandWidth, height), UiTheme.Good);
            _fillMaterial = (StandardMaterial3D)_fill.MaterialOverride;
            Text(parent, OnTop(x, 0.76f, 0.004f), name, 72, UiTheme.TextDim);
            Number = Text(parent, OnTop(x, 0.6f, 0.004f), "", 110, UiTheme.Text);
        }

        public void Show(float share, string number, float warnUnder)
        {
            share = Mathf.Clamp(share, 0f, 1f);
            Number.Text = number;
            _fill.Visible = share > 0f;
            // The bar fills from the left: its width scaled by the share, its center moved to match.
            Vector3 center = _fill.Transform.Origin;
            center.X = _left + BandWidth * share / 2f;
            _fill.Transform = new Transform3D(FaceBasis() * Basis.FromScale(new Vector3(Mathf.Max(share, 1e-3f), 1f, 1f)), center);
            _fillMaterial.AlbedoColor = share < warnUnder ? UiTheme.Short : UiTheme.Good;
        }
    }
}
