using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation.Space;

/// <summary>
/// Draws a star system around the player's ship. Every body is placed relative to the ship (drawn
/// between the last two ticks), so the scene's origin stays at the ship and Godot's float positions
/// never see the system's large coordinates. Two views: the cockpit (the default; the camera at the
/// pilot's eye, the cockpit model around it) and outside (a chase camera behind the whole ship).
/// See docs/blueprints/space.md.
/// </summary>
public partial class SpaceView : Node3D
{
    private const float CockpitNear = 0.05f;
    private const float OutsideNear = 0.5f;
    private const float Far = 1_000_000f;

    /// <summary>How far away the star backdrop and the sun's disc are drawn (inside the far plane).</summary>
    private const float SkyDistance = 800_000f;

    /// <summary>The dust cube's side (m): motes fixed in space, wrapped around the ship, so speed shows away from rocks.</summary>
    private const float DustCube = 400f;

    /// <summary>The chase camera's place behind and above the ship, in the ship's frame (m).</summary>
    private static readonly Vector3 ChaseOffset = new(0f, 4.5f, 22f);

    private StarSystem _system = null!;
    private Camera3D _camera = null!;
    private DirectionalLight3D _sun = null!;

    /// <summary>The sun's strength: soft beside the ambient fill (<see cref="Environment"/>).</summary>
    private const float SunEnergy = 0.6f;
    private MeshInstance3D _planet = null!;
    private MeshInstance3D _sunDisc = null!;
    private Node3D _shipModel = null!;
    private Node3D _cockpit = null!;
    private MultiMeshInstance3D _stars = null!;
    private MultiMeshInstance3D _dust = null!;
    private Vector3[] _dustPoints = Array.Empty<Vector3>();
    private readonly List<(Rock Rock, MeshInstance3D Node)> _rocks = new();
    private Quaternion _chase = Quaternion.Identity;

    /// <summary>
    /// The look of space: a near-black background, and an ambient fill strong enough that a surface
    /// turned from the sun keeps over half the light of one facing it. The ship and its cockpit turn
    /// through the sun all the time, so a hard light would swing them between white and black.
    /// </summary>
    public Godot.Environment Environment { get; } = new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color,
        BackgroundColor = new Color(0.01f, 0.01f, 0.025f),
        AmbientLightSource = Godot.Environment.AmbientSource.Color,
        AmbientLightColor = new Color(0.62f, 0.64f, 0.70f),
        AmbientLightEnergy = 0.8f,
        TonemapMode = Godot.Environment.ToneMapper.Linear
    };

    /// <summary>Whether the outside (chase) view is shown instead of the cockpit.</summary>
    public bool Outside { get; set; }

    /// <summary>The camera in use, for the testing code.</summary>
    public Camera3D Camera => _camera;

    /// <summary>Builds the nodes for a system's bodies. Call once, before the view enters the tree.</summary>
    public void Initialize(StarSystem system)
    {
        _system = system;
        _camera = new Camera3D
        {
            Name = "Camera",
            Near = CockpitNear,
            Far = Far,
            Fov = 75f
        };
        AddChild(_camera);
        _cockpit = ModelLibrary.Instance("ships/scout_cockpit");
        _cockpit.Name = "Cockpit";
        _camera.AddChild(_cockpit);

        _shipModel = ModelLibrary.Instance("ships/scout");
        _shipModel.Name = "Ship";
        AddChild(_shipModel);

        _sun = new DirectionalLight3D
        {
            Name = "Sun",
            LightEnergy = SunEnergy,
            ShadowEnabled = false
        };
        AddChild(_sun);
        _sunDisc = new MeshInstance3D
        {
            Name = "SunDisc",
            Mesh = new SphereMesh
            {
                Radius = 9_000f,
                Height = 18_000f,
                RadialSegments = 16,
                Rings = 8
            },
            MaterialOverride = Unshaded(new Color(1f, 0.93f, 0.75f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_sunDisc);

        _planet = new MeshInstance3D
        {
            Name = "Planet",
            Mesh = new SphereMesh
            {
                Radius = system.PlanetRadius,
                Height = system.PlanetRadius * 2f,
                RadialSegments = 160,
                Rings = 80
            },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.34f, 0.43f, 0.30f),
                Roughness = 1f,
                RimEnabled = true,
                Rim = 0.6f,
                RimTint = 0.2f
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_planet);

        foreach (Rock rock in system.Rocks)
        {
            var node = new MeshInstance3D
            {
                Mesh = RockMesh(rock),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(node);
            _rocks.Add((rock, node));
        }
        BuildStars();
        BuildDust();
    }

    /// <summary>Makes this view's camera the one drawn.</summary>
    public void Activate()
    {
        _camera.MakeCurrent();
    }

    /// <summary>Places everything for this frame: the ship drawn a fraction alpha of the way from its last pose to its current one.</summary>
    public void Sync(float alpha, float delta)
    {
        if (_system.Ship is not Ship ship)
        {
            return;
        }
        SpacePos anchor = SpacePos.Lerp(ship.PreviousPosition, ship.Position, alpha);
        Quaternion shipRotation = ship.PreviousRotation.Slerp(ship.Rotation, alpha).Normalized();

        _shipModel.Visible = Outside;
        _shipModel.Transform = new Transform3D(new Basis(shipRotation), Vector3.Zero);
        _cockpit.Visible = !Outside;
        if (Outside)
        {
            // Turns after the ship with a little lag, so a turn shows.
            _chase = _chase.Slerp(shipRotation, Mathf.Min(1f, delta * 6f)).Normalized();
            _camera.Near = OutsideNear;
            _camera.Transform = new Transform3D(new Basis(_chase), _chase * ChaseOffset);
        }
        else
        {
            _chase = shipRotation;
            _camera.Near = CockpitNear;
            _camera.Transform = new Transform3D(new Basis(shipRotation), shipRotation * ship.Def.EyePoint);
        }

        _planet.Position = _system.PlanetCenter - anchor;
        Vector3 toStar = (_system.StarPosition - anchor).Normalized();
        _sunDisc.Position = _camera.Position + toStar * SkyDistance;
        _sun.Basis = Basis.LookingAt(-toStar, Mathf.Abs(toStar.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        _stars.Position = _camera.Position;

        foreach ((Rock rock, MeshInstance3D node) in _rocks)
        {
            SpacePos at = rock.Dynamic ? SpacePos.Lerp(rock.PreviousPosition, rock.Position, alpha) : rock.Position;
            Quaternion rotation = rock.Dynamic ? rock.PreviousRotation.Slerp(rock.Rotation, alpha).Normalized() : rock.Rotation;
            node.Transform = new Transform3D(new Basis(rotation), at - anchor);
        }
        MoveDust(anchor);
    }

    private static StandardMaterial3D Unshaded(Color color)
    {
        return new StandardMaterial3D
        {
            AlbedoColor = color,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
    }

    /// <summary>A rock's hull as a flat-shaded mesh: the icosahedron's faces over its stretched points.</summary>
    private static ArrayMesh RockMesh(Rock rock)
    {
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        int[] faces = SystemGenerator.IcosahedronFaces;
        for (int i = 0; i < faces.Length; i += 3)
        {
            Vector3 a = rock.Points[faces[i]];
            Vector3 b = rock.Points[faces[i + 1]];
            Vector3 c = rock.Points[faces[i + 2]];
            // Godot's front faces wind clockwise; turn each face to look away from the rock's middle.
            Vector3 normal = (c - a).Cross(b - a).Normalized();
            if (normal.Dot((a + b + c) / 3f) < 0f)
            {
                (b, c) = (c, b);
                normal = -normal;
            }
            foreach (Vector3 v in new[] { a, b, c })
            {
                surface.SetNormal(normal);
                surface.AddVertex(v);
            }
        }
        ArrayMesh mesh = surface.Commit();
        Color color = rock.Dynamic ? new Color(0.50f, 0.46f, 0.42f) : new Color(0.38f, 0.35f, 0.33f);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = 1f
        });
        return mesh;
    }

    /// <summary>Stars on a far sphere that moves with the camera and never turns, so they only show rotation.</summary>
    private void BuildStars()
    {
        var random = new Random(3);
        var multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new SphereMesh
            {
                Radius = 1_400f,
                Height = 2_800f,
                RadialSegments = 4,
                Rings = 2
            },
            InstanceCount = 1500
        };
        for (int i = 0; i < multi.InstanceCount; i++)
        {
            Vector3 d = new Vector3(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1).Normalized();
            multi.SetInstanceTransform(i, new Transform3D(Basis.Identity, d * SkyDistance));
        }
        _stars = new MultiMeshInstance3D
        {
            Name = "Stars",
            Multimesh = multi,
            MaterialOverride = Unshaded(new Color(0.85f, 0.88f, 0.95f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_stars);
    }

    private void BuildDust()
    {
        var random = new Random(5);
        _dustPoints = new Vector3[1500];
        for (int i = 0; i < _dustPoints.Length; i++)
        {
            _dustPoints[i] = new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * DustCube;
        }
        var multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new BoxMesh
            {
                Size = new Vector3(0.25f, 0.25f, 0.25f)
            },
            InstanceCount = _dustPoints.Length
        };
        _dust = new MultiMeshInstance3D
        {
            Name = "Dust",
            Multimesh = multi,
            MaterialOverride = Unshaded(new Color(0.55f, 0.56f, 0.62f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_dust);
    }

    /// <summary>Places each mote at its point in space, wrapped into the dust cube centered on the ship.</summary>
    private void MoveDust(SpacePos anchor)
    {
        for (int i = 0; i < _dustPoints.Length; i++)
        {
            Vector3 p = _dustPoints[i];
            var offset = new Vector3((float)Wrap(p.X - anchor.X), (float)Wrap(p.Y - anchor.Y), (float)Wrap(p.Z - anchor.Z));
            _dust.Multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, offset));
        }
    }

    private static double Wrap(double value)
    {
        double half = DustCube / 2.0;
        double m = value % DustCube;
        if (m < -half)
        {
            m += DustCube;
        }
        else if (m > half)
        {
            m -= DustCube;
        }
        return m;
    }
}
