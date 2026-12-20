using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Prototype;

/// <summary>
/// PROTOTYPE (throwaway): flies the <see cref="FlightSim"/>. Steps it on a fixed 30 Hz clock,
/// draws every body relative to the ship (the scene's origin stays at the ship, so Godot's float
/// positions never see the 1e8 m coordinates), interpolates between ticks, and reads the keyboard
/// and mouse into the ship's intent.
/// Controls: W/S thrust, A/D strafe, Space/C up and down, mouse (or arrows) pitch and yaw, Q/E roll,
/// Shift boost, left click fire, Tab flight assist, G wingman follow/hold, Esc free the mouse.
/// </summary>
public partial class SpaceFlightView : Node3D
{
    private FlightSim _sim = null!;
    private readonly Dictionary<SpaceBody, Node3D> _nodes = new();
    private Camera3D _camera = null!;
    private Label _hud = null!;
    private MultiMeshInstance3D _dust = null!;
    private Vector3[] _dustPoints = Array.Empty<Vector3>();
    private MeshInstance3D _beam = null!;
    private double _accumulator;
    private Vector2 _mouse;
    private bool _fire;
    private float _beamTime;
    private Basis _cameraBasis = Basis.Identity;
    private PosD _anchor;
    private string? _shotPath;
    private double _autoTime;
    private bool _auto;

    public override void _Ready()
    {
        _sim = new FlightSim(seed: 7);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--autofly")
            {
                _auto = true;
            }
            else if (arg.StartsWith("--shot="))
            {
                _shotPath = arg["--shot=".Length..];
            }
        }

        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.01f, 0.01f, 0.03f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.25f, 0.27f, 0.35f),
            AmbientLightEnergy = 0.6f,
        };
        AddChild(new WorldEnvironment { Environment = environment });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35, 40, 0), LightEnergy = 1.3f });

        _camera = new Camera3D { Far = 20000f, Near = 0.2f, Fov = 70f };
        AddChild(_camera);
        _camera.MakeCurrent();

        foreach (SpaceBody body in _sim.Bodies)
        {
            var node = new MeshInstance3D { Mesh = MeshFor(body) };
            AddChild(node);
            _nodes[body] = node;
        }
        BuildStars();
        BuildDust();
        _beam = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.15f, 0.15f, 1f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.4f, 0.2f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            Visible = false,
        };
        AddChild(_beam);

        var layer = new CanvasLayer();
        AddChild(layer);
        _hud = new Label { Position = new Vector2(12, 10) };
        _hud.AddThemeColorOverride("font_color", new Color(0.7f, 0.95f, 1f));
        layer.AddChild(_hud);
        var reticle = new Label { Text = "+", HorizontalAlignment = HorizontalAlignment.Center, AnchorLeft = 0.5f, AnchorTop = 0.5f, Position = new Vector2(-4, -12) };
        reticle.SetAnchorsPreset(Control.LayoutPreset.Center);
        layer.AddChild(reticle);

        if (!_auto)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public override void _ExitTree()
    {
        _sim.Dispose();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _mouse += motion.Relative;
        }
        else if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            if (button.Pressed && Input.MouseMode != Input.MouseModeEnum.Captured)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
            else
            {
                _fire = button.Pressed;
            }
        }
        else if (@event is InputEventKey { Pressed: true, Echo: false } key)
        {
            switch (key.Keycode)
            {
                case Key.Escape:
                    Input.MouseMode = Input.MouseModeEnum.Visible;
                    break;
                case Key.Tab:
                    _sim.Assist = !_sim.Assist;
                    break;
                case Key.G:
                    _sim.Order = _sim.Order == WingmanOrder.Follow ? WingmanOrder.Hold : WingmanOrder.Follow;
                    break;
            }
        }
    }

    public override void _Process(double delta)
    {
        _accumulator += Math.Min(delta, 0.25);
        while (_accumulator >= FlightSim.Tick)
        {
            _sim.Intent = ReadIntent();
            _sim.Step();
            _accumulator -= FlightSim.Tick;
            if (_sim.LastShot is { } shot && _sim.Intent.Fire)
            {
                _beamTime = 0.08f;
            }
        }
        float alpha = (float)(_accumulator / FlightSim.Tick);
        Draw(alpha, (float)delta);

        if (_auto)
        {
            _autoTime += delta;
            if (_autoTime > 6.0)
            {
                if (_shotPath is not null)
                {
                    GetViewport().GetTexture().GetImage().SavePng(_shotPath);
                }
                GetTree().Quit();
            }
        }
    }

    private ShipIntent ReadIntent()
    {
        if (_auto)
        {
            return new ShipIntent { Thrust = new Vector3(0, 0, -1), Turn = new Vector3(0.05f, 0.15f, 0), Fire = _autoTime > 3 && _autoTime < 3.5 };
        }
        float Axis(Key negative, Key positive)
        {
            return (Input.IsKeyPressed(positive) ? 1f : 0f) - (Input.IsKeyPressed(negative) ? 1f : 0f);
        }
        Vector2 look = _mouse * 0.02f;
        _mouse = Vector2.Zero;
        var turn = new Vector3(
            Math.Clamp(-look.Y + Axis(Key.Up, Key.Down) * -1f, -1f, 1f),
            Math.Clamp(-look.X + Axis(Key.Right, Key.Left), -1f, 1f),
            Axis(Key.E, Key.Q));
        return new ShipIntent
        {
            Thrust = new Vector3(Axis(Key.A, Key.D), Axis(Key.C, Key.Space), Axis(Key.W, Key.S)),
            Turn = turn,
            Boost = Input.IsKeyPressed(Key.Shift),
            Fire = _fire,
        };
    }

    private void Draw(float alpha, float delta)
    {
        SpaceBody ship = _sim.Ship;
        _anchor = PosD.Lerp(ship.PreviousPosition, ship.Position, alpha);
        foreach ((SpaceBody body, Node3D node) in _nodes)
        {
            PosD at = PosD.Lerp(body.PreviousPosition, body.Position, alpha);
            Quaternion rotation = body.PreviousRotation.Slerp(body.Rotation, alpha);
            node.Transform = new Transform3D(new Basis(rotation), at - _anchor);
        }

        // Chase camera: behind and above the ship, turning after it with a little lag.
        Basis shipBasis = new(ship.PreviousRotation.Slerp(ship.Rotation, alpha));
        _cameraBasis = new Basis(_cameraBasis.GetRotationQuaternion().Slerp(shipBasis.GetRotationQuaternion(), Math.Min(1f, delta * 8f)));
        _camera.Transform = new Transform3D(_cameraBasis, _cameraBasis * new Vector3(0, 3.2f, 13f));

        MoveDust();

        _beamTime -= delta;
        if (_sim.LastShot is { } shot && _beamTime > 0)
        {
            Vector3 from = shot.From - _anchor;
            Vector3 to = shot.To - _anchor;
            _beam.Visible = true;
            _beam.Transform = new Transform3D(Basis.LookingAt(to - from, Vector3.Up).Scaled(new Vector3(1, 1, (to - from).Length())), (from + to) / 2);
        }
        else
        {
            _beam.Visible = false;
        }

        float speed = ship.Velocity.Length();
        _hud.Text = $"speed {speed,6:F1} m/s   assist {(_sim.Assist ? "ON " : "OFF")} (Tab)   wingman {_sim.Order} (G)\n"
            + $"physics {_sim.LastStepMs:F2} ms/tick   fps {Engine.GetFramesPerSecond()}   ship at {ship.Position.Length / 1000:F1} km from the system origin\n"
            + "W/S thrust  A/D strafe  Space/C up/down  mouse pitch/yaw  Q/E roll  Shift boost  click fire  Esc mouse";
    }

    private Mesh MeshFor(SpaceBody body)
    {
        switch (body.Kind)
        {
            case BodyKind.Ship:
            case BodyKind.Wingman:
            {
                var mesh = new BoxMesh { Size = body.HalfExtents * 2f };
                mesh.Material = new StandardMaterial3D { AlbedoColor = body.Kind == BodyKind.Ship ? new Color(0.85f, 0.88f, 0.95f) : new Color(0.4f, 0.75f, 0.55f) };
                return mesh;
            }
            case BodyKind.Rock:
                return Triangles(body.Points, FlightSim.IcosahedronFaces, body.Dynamic ? new Color(0.55f, 0.5f, 0.45f) : new Color(0.4f, 0.37f, 0.35f), clockwise: true);
            default:
                return Triangles(_sim.StationVertices, _sim.StationIndices, new Color(0.6f, 0.65f, 0.75f), clockwise: false);
        }
    }

    // A flat-shaded mesh from triangles; Godot faces are clockwise from the front.
    private static ArrayMesh Triangles(Vector3[] vertices, int[] indices, Color color, bool clockwise)
    {
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < indices.Length; i += 3)
        {
            Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
            if (!clockwise)
            {
                (b, c) = (c, b);
            }
            Vector3 normal = (c - a).Cross(b - a).Normalized();
            if (normal.Dot((a + b + c) / 3f) < 0f && clockwise)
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
        var mesh = surface.Commit();
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D { AlbedoColor = color, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
        return mesh;
    }

    // Stars far away on a sphere that turns with nothing (they only show rotation).
    private void BuildStars()
    {
        var random = new Random(3);
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new SphereMesh { Radius = 8f, Height = 16f, RadialSegments = 4, Rings = 2 }, InstanceCount = 1500 };
        for (int i = 0; i < multi.InstanceCount; i++)
        {
            Vector3 d = new Vector3(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1).Normalized();
            multi.SetInstanceTransform(i, new Transform3D(Basis.Identity, d * 15000f));
        }
        var stars = new MultiMeshInstance3D { Multimesh = multi, MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.White, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } };
        stars.Name = "Stars";
        AddChild(stars);
    }

    // Dust fixed in space around the ship, wrapped into a cube, so speed shows even far from rocks.
    private void BuildDust()
    {
        var random = new Random(5);
        _dustPoints = new Vector3[600];
        for (int i = 0; i < _dustPoints.Length; i++)
        {
            _dustPoints[i] = new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * 120f;
        }
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.08f, 0.08f) }, InstanceCount = _dustPoints.Length };
        _dust = new MultiMeshInstance3D { Multimesh = multi, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.7f, 0.7f, 0.8f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } };
        AddChild(_dust);
    }

    private void MoveDust()
    {
        // Each mote's place in space, wrapped into a 120 m cube centred on the ship.
        for (int i = 0; i < _dustPoints.Length; i++)
        {
            Vector3 p = _dustPoints[i];
            var offset = new Vector3(
                (float)Wrap(p.X - _anchor.X),
                (float)Wrap(p.Y - _anchor.Y),
                (float)Wrap(p.Z - _anchor.Z));
            _dust.Multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, offset));
        }
    }

    private static double Wrap(double value)
    {
        double m = value % 120.0;
        if (m < -60)
        {
            m += 120;
        }
        else if (m > 60)
        {
            m -= 120;
        }
        return m;
    }

    // Stars ride with the camera's position (never its rotation), so they stay at infinity.
    public override void _PhysicsProcess(double delta)
    {
        GetNode<Node3D>("Stars").Position = _camera.Position;
    }
}
