using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation.Space;

/// <summary>
/// A planet as seen from space, a unit sphere scaled to the planet by whoever places it: its
/// surface with its clouds (planet.gdshader), its atmosphere's shell, and a Gas giant's rings, all
/// in a frame turned and leaned by its look (<see cref="PlanetLook"/>) so one base map reads as a
/// new world from most angles. It lights itself: <see cref="SetSun"/> each frame with the direction
/// from the planet toward the star.
/// </summary>
public partial class PlanetVisual : Node3D
{
    private const string Folder = "res://assets/space/planets/";

    // Shared by every planet: one sphere mesh and the shaders.
    private static SphereMesh? _sphere;
    private static Shader? _surfaceShader;
    private static Shader? _atmosphereShader;
    private static Shader? _ringShader;

    private ShaderMaterial _surface = null!;
    private ShaderMaterial _atmosphere = null!;
    private ShaderMaterial? _rings;

    /// <summary>The atmosphere shell's radius over the planet's.</summary>
    public const float AtmosphereScale = 1.025f;

    /// <summary>Builds the planet's parts. Call once, before it enters the tree.</summary>
    public void Initialize(PlanetKind kind, PlanetLook look, int seed)
    {
        _sphere ??= new SphereMesh
        {
            Radius = 1f,
            Height = 2f,
            RadialSegments = 160,
            Rings = 80
        };
        _surfaceShader ??= GD.Load<Shader>(Folder + "planet.gdshader");
        _atmosphereShader ??= GD.Load<Shader>(Folder + "planet_atmosphere.gdshader");
        _ringShader ??= GD.Load<Shader>(Folder + "planet_rings.gdshader");

        PlanetPalettes.Palette palette = PlanetPalettes.For(kind, look);
        // The frame: the map turned about the pole, then the pole leaned toward its own way around.
        Vector3 leanAxis = new Vector3(Mathf.Cos(look.TiltToward), 0f, Mathf.Sin(look.TiltToward));
        var frame = new Node3D
        {
            Name = "Frame",
            Basis = new Basis(leanAxis, look.Tilt) * new Basis(Vector3.Up, look.Turn)
        };
        AddChild(frame);

        _surface = new ShaderMaterial
        {
            Shader = _surfaceShader
        };
        _surface.SetShaderParameter("base_map", GD.Load<Texture2D>($"{Folder}{MapName(kind)}_{look.Variant}.png"));
        _surface.SetShaderParameter("kind", (int)kind);
        _surface.SetShaderParameter("level", look.Level);
        _surface.SetShaderParameter("bands", (float)look.Bands);
        for (int i = 0; i < palette.Slots.Length; i++)
        {
            _surface.SetShaderParameter("c" + i, palette.Slots[i]);
        }
        _surface.SetShaderParameter("atmosphere", palette.Atmosphere);
        _surface.SetShaderParameter("atmosphere_strength", palette.AtmosphereStrength);
        if (look.Clouds >= 0)
        {
            _surface.SetShaderParameter("cloud_map", GD.Load<Texture2D>($"{Folder}clouds_{look.Clouds}.png"));
            _surface.SetShaderParameter("cloud_cover", look.CloudCover);
            _surface.SetShaderParameter("cloud_turn", look.CloudTurn);
            _surface.SetShaderParameter("cloud_color", palette.Clouds);
        }
        frame.AddChild(new MeshInstance3D
        {
            Name = "Surface",
            Mesh = _sphere,
            MaterialOverride = _surface,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        _atmosphere = new ShaderMaterial
        {
            Shader = _atmosphereShader
        };
        _atmosphere.SetShaderParameter("color", palette.Atmosphere);
        _atmosphere.SetShaderParameter("strength", palette.AtmosphereStrength * 1.6f);
        _atmosphere.SetShaderParameter("thickness", 1f - 1f / AtmosphereScale);
        frame.AddChild(new MeshInstance3D
        {
            Name = "Atmosphere",
            Mesh = _sphere,
            Scale = Vector3.One * AtmosphereScale,
            MaterialOverride = _atmosphere,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        if (look.Rings)
        {
            _rings = new ShaderMaterial
            {
                Shader = _ringShader
            };
            _rings.SetShaderParameter("inner", look.RingInner);
            _rings.SetShaderParameter("outer", look.RingOuter);
            _rings.SetShaderParameter("color_a", palette.RingA);
            _rings.SetShaderParameter("color_b", palette.RingB);
            _rings.SetShaderParameter("seed", (float)(seed % 1000));
            frame.AddChild(new MeshInstance3D
            {
                Name = "Rings",
                Mesh = new PlaneMesh
                {
                    Size = Vector2.One * look.RingOuter * 2f
                },
                MaterialOverride = _rings,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }

    /// <summary>Lights the planet from the star: the direction from the planet toward it, in world space.</summary>
    public void SetSun(Vector3 towardStar)
    {
        _surface.SetShaderParameter("sun_dir", towardStar);
        _atmosphere.SetShaderParameter("sun_dir", towardStar);
        _rings?.SetShaderParameter("sun_dir", towardStar);
    }

    private static string MapName(PlanetKind kind) => kind switch
    {
        PlanetKind.Barren => "barren",
        PlanetKind.Ice => "ice",
        PlanetKind.Molten => "molten",
        PlanetKind.GasGiant => "gasgiant",
        _ => "temperate"
    };
}
