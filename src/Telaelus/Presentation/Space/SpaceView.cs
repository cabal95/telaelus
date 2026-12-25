using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation.Space;

/// <summary>
/// Draws a star system around the player's ship. Every body is placed relative to the ship (drawn
/// between the last two ticks), so the scene's origin stays at the ship and Godot's float positions
/// never see the system's large coordinates. Two views: the cockpit (the default; the camera at the
/// pilot's eye, the cockpit model around it) and outside (a chase camera behind the whole ship).
/// Riding along, the scene is drawn round an AI ship instead, the chase camera behind it.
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

    /// <summary>A mote's size (m): the box's side, and a streak's width.</summary>
    private const float MoteSize = 0.25f;

    /// <summary>Far bodies are drawn this far out along their direction, scaled to the same angle: in front of the stars.</summary>
    private const float FarBodyDistance = SkyDistance * 0.9f;

    /// <summary>The fewest radians a far planet covers (about 2 pixels at 720 lines), so its marker always has something under it.</summary>
    private const float MinPlanetAngle = 0.0036f;

    /// <summary>Cruise speeds the streaks and the blue shift span: none at the slowest, full at this (m/s).</summary>
    private const double FullStreakSpeed = 1e8;

    /// <summary>A full streak's length (m), and how fast the dust seems to rush past while cruising (m/s).</summary>
    private const float StreakLength = 40f;
    private const float StreakRush = 1_800f;

    /// <summary>How long the flash at engaging and dropping out lasts (s), and the streaks' fade after a drop-out.</summary>
    private const float FlashSeconds = 0.2f;
    private const float StreakFadeSeconds = 0.5f;

    /// <summary>The chase camera's place behind and above a ship 10 m long, in the ship's frame (m); a longer ship's is farther in proportion (<see cref="ChaseOffset"/>).</summary>
    private static readonly Vector3 ChaseOffsetPerTenMeters = new(0f, 4.5f, 22f);

    /// <summary>The chase camera's place for a ship type: the same view of a larger ship, from farther back.</summary>
    private static Vector3 ChaseOffset(ShipDef def) => ChaseOffsetPerTenMeters * (def.HalfExtents.Z / 5f);

    private StarSystem _system = null!;
    private Camera3D _camera = null!;
    private DirectionalLight3D _sun = null!;

    /// <summary>The sun's strength: soft beside the ambient fill (<see cref="Environment"/>).</summary>
    private const float SunEnergy = 0.6f;
    private readonly List<(PlanetBody Planet, PlanetVisual Node)> _planets = new();
    private MeshInstance3D _sunDisc = null!;
    private MeshInstance3D _sunHalo = null!;

    /// <summary>The fewest radians the sun's disc covers (its radius), so from the outer planets it is still a few pixels.</summary>
    private const float MinSunAngle = 0.004f;

    /// <summary>The halo's size over the disc's (its width over the disc's radius).</summary>
    private const float HaloScale = 7f;
    private Node3D _shipModel = null!;
    private Node3D _cockpit = null!;
    private CockpitGauges _gauges = null!;
    private MultiMeshInstance3D _stars = null!;
    private MultiMeshInstance3D _dust = null!;
    private Vector3[] _dustPoints = Array.Empty<Vector3>();
    private readonly List<(Rock Rock, MeshInstance3D Node)> _rocks = new();
    private readonly Dictionary<Station, Node3D> _stations = new();
    private readonly Dictionary<CargoPod, Node3D> _pods = new();
    private readonly Dictionary<AiShip, Node3D> _aiShips = new();
    private LaserView _lasers = null!;
    private long _shownHitTick = -1;
    private float _hitShake;
    private float _hitShakeLeft;

    /// <summary>Seconds a damaging hit shakes the view.</summary>
    private const float HitShakeSeconds = 0.4f;
    private Quaternion _chase = Quaternion.Identity;
    private Vector3[] _starDirections = Array.Empty<Vector3>();
    private StandardMaterial3D _dustMaterial = null!;
    private ColorRect _flash = null!;
    private float _flashLeft;
    private float _streak;
    private bool _starsTinted;
    private CruiseState _shownCruise;
    private SpacePos _dustAnchor;
    private readonly Random _shake = new(11);

    private static readonly Color DustColor = new(0.55f, 0.56f, 0.62f);
    private static readonly Color StreakColor = new(0.78f, 0.86f, 1f);
    private static readonly Color StarColor = new(0.85f, 0.88f, 0.95f);
    private static readonly Color AheadTint = new(0.55f, 0.72f, 1f);
    private static readonly Color BehindTint = new(1f, 0.62f, 0.5f);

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

    /// <summary>The AI ship the camera rides behind (null: the player's own ship).</summary>
    public AiShip? Ridden { get; private set; }

    /// <summary>How long the camera glides to a newly ridden ship (s).</summary>
    private const float GlideSeconds = 0.5f;

    /// <summary>Where the camera was in the system as a glide began, and the glide's time left (s).</summary>
    private SpacePos _glideFrom;
    private float _glideLeft;
    private bool _drawn;

    /// <summary>
    /// Rides behind an AI ship, or the player's own with null. The camera glides from where it is
    /// to its new place over <see cref="GlideSeconds"/>, so a change reads as a move, not a cut.
    /// </summary>
    public void Ride(AiShip? ai)
    {
        if (ai == Ridden)
        {
            return;
        }
        if (_drawn)
        {
            _glideFrom = Anchor + _camera.Position;
            _glideLeft = GlideSeconds;
        }
        Ridden = ai;
        if (ai is null)
        {
            _glideLeft = 0f;
        }
    }

    /// <summary>The camera in use, for the testing code and the HUD's markers.</summary>
    public Camera3D Camera => _camera;

    /// <summary>Where the scene's origin is in the system this frame (the ship, drawn between ticks).</summary>
    public SpacePos Anchor { get; private set; }

    /// <summary>
    /// The reticle's line of sight in the player's ship's frame as last drawn: the camera's place
    /// and its center's direction (the chase camera's lag included). Null riding along. The player's
    /// guns aim down it (<see cref="ShipIntent.AimFrom"/>).
    /// </summary>
    public (Vector3 From, Vector3 Along)? AimLine { get; private set; }

    /// <summary>The streaks' strength this frame, 0 to 1 (for the snapshot).</summary>
    public float Streak => _streak;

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
        _gauges = new CockpitGauges();
        _cockpit.AddChild(_gauges);

        _shipModel = ModelLibrary.Instance("ships/scout");
        _shipModel.Name = "Ship";
        AddChild(_shipModel);
        _lasers = new LaserView
        {
            Name = "Lasers"
        };
        AddChild(_lasers);
        _lasers.Bind(system);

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
            // A unit sphere, scaled each frame to the angle the star covers.
            Mesh = new SphereMesh
            {
                Radius = 1f,
                Height = 2f,
                RadialSegments = 48,
                Rings = 24
            },
            MaterialOverride = Unshaded(new Color(1f, 0.93f, 0.75f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_sunDisc);
        var glow = new Gradient();
        glow.SetColor(0, new Color(1f, 0.85f, 0.6f, 0.55f));
        glow.SetColor(1, new Color(1f, 0.7f, 0.4f, 0f));
        glow.AddPoint(0.25f, new Color(1f, 0.8f, 0.55f, 0.2f));
        _sunHalo = new MeshInstance3D
        {
            Name = "SunHalo",
            Mesh = new QuadMesh
            {
                Size = Vector2.One
            },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                BillboardKeepScale = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                AlbedoTexture = new GradientTexture2D
                {
                    Gradient = glow,
                    Fill = GradientTexture2D.FillEnum.Radial,
                    FillFrom = new Vector2(0.5f, 0.5f),
                    FillTo = new Vector2(1f, 0.5f),
                    Width = 128,
                    Height = 128
                }
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_sunHalo);

        // Each a unit sphere and its parts, scaled to the planet each frame.
        foreach (PlanetBody planet in system.Layout.PlanetBodies)
        {
            var node = new PlanetVisual
            {
                Name = "Planet " + planet.Name
            };
            node.Initialize(planet.Kind, planet.Look, system.Key.ContentSeed * 31 + planet.Index);
            AddChild(node);
            _planets.Add((planet, node));
        }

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

        var flashLayer = new CanvasLayer
        {
            Name = "CruiseFlash",
            Layer = 4
        };
        AddChild(flashLayer);
        _flash = new ColorRect
        {
            Color = Colors.White,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _flash.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        flashLayer.AddChild(_flash);
    }

    /// <summary>Makes this view's camera the one drawn.</summary>
    public void Activate()
    {
        _camera.MakeCurrent();
    }

    /// <summary>Places everything for this frame: the ship drawn a fraction alpha of the way from its last pose to its current one.</summary>
    /// <summary>The AI ships drawn now (awake and within the far plane), for the snapshot.</summary>
    public int AiShipsShown => _aiShips.Values.Count(node => node.Visible);

    /// <summary>Laser bolts drawn this frame.</summary>
    public int BoltsShown => _lasers.BoltsShown;

    /// <summary>The cockpit's Fuel and Hull screens as shown, for the snapshot.</summary>
    public (string Fuel, string Hull) CockpitGaugeText => (_gauges.FuelText, _gauges.HullText);

    public void Sync(float alpha, float delta)
    {
        if (_system.Ship is not Ship ship)
        {
            return;
        }
        if (Ridden is { Ship: null } lost)
        {
            Ride(RideAlong.After(_system, lost));
        }
        SpacePos own = SpacePos.Lerp(ship.PreviousPosition, ship.Position, alpha);
        Quaternion shipRotation = ship.PreviousRotation.Slerp(ship.Rotation, alpha).Normalized();
        SpacePos anchor = own;
        bool riding = Ridden?.Ship is not null;

        _shipModel.Visible = Outside || riding;
        _shipModel.Transform = new Transform3D(new Basis(shipRotation), Vector3.Zero);
        _cockpit.Visible = !Outside && !riding;
        _gauges.Refresh(_system, ship.Def);
        if (riding)
        {
            // The scene is drawn round the ridden ship; the player's ship is drawn at its place.
            Ship ridden = Ridden!.Ship!;
            anchor = SpacePos.Lerp(ridden.PreviousPosition, ridden.Position, alpha);
            Quaternion rotation = ridden.PreviousRotation.Slerp(ridden.Rotation, alpha).Normalized();
            _shipModel.Transform = new Transform3D(new Basis(shipRotation), own - anchor);
            _chase = _chase.Slerp(rotation, Mathf.Min(1f, delta * 6f)).Normalized();
            _camera.Near = OutsideNear;
            Vector3 place = _chase * ChaseOffset(ridden.Def);
            if (_glideLeft > 0f)
            {
                _glideLeft = Mathf.Max(0f, _glideLeft - delta);
                float t = 1f - _glideLeft / GlideSeconds;
                t = t * t * (3f - 2f * t);
                place = (_glideFrom - anchor).Lerp(place, t);
            }
            _camera.Transform = new Transform3D(new Basis(_chase), place);
        }
        else if (Outside)
        {
            // Turns after the ship with a little lag, so a turn shows.
            _chase = _chase.Slerp(shipRotation, Mathf.Min(1f, delta * 6f)).Normalized();
            _camera.Near = OutsideNear;
            _camera.Transform = new Transform3D(new Basis(_chase), _chase * ChaseOffset(ship.Def));
        }
        else
        {
            _chase = shipRotation;
            _camera.Near = CockpitNear;
            _camera.Transform = new Transform3D(new Basis(shipRotation), shipRotation * ship.Def.EyePoint);
        }

        Anchor = anchor;
        Quaternion toShip = shipRotation.Inverse();
        AimLine = riding ? null : (toShip * _camera.Position, (toShip * -_camera.Basis.Z).Normalized());
        _drawn = true;
        CruiseDrive cruise = _system.Cruise;
        if (cruise.State == CruiseState.Charging && !Outside && !riding)
        {
            // The charge shakes the cockpit, more as it nears its end.
            float strength = 0.015f + 0.06f * (1f - cruise.ChargeLeft / CruiseDrive.ChargeSeconds);
            _camera.Position += new Vector3(_shake.NextSingle() - 0.5f, _shake.NextSingle() - 0.5f, 0f) * strength;
        }
        ShakeOnHit(delta, riding);
        PlacePods(anchor);
        PlaceAiShips(anchor, alpha);
        _lasers.Sync(anchor, alpha, delta);
        foreach ((PlanetBody planet, PlanetVisual node) in _planets)
        {
            PlaceFar(node, planet.Center, planet.Radius, anchor);
            node.SetSun(CruiseDrive.Direction(planet.Center, _system.StarPosition));
        }
        Vector3 toStar = (_system.StarPosition - anchor).Normalized();
        PlaceSun(SpacePos.Distance(_system.StarPosition, anchor), toStar);
        _sun.Basis = Basis.LookingAt(-toStar, Mathf.Abs(toStar.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        _stars.Position = _camera.Position;

        foreach ((Rock rock, MeshInstance3D node) in _rocks)
        {
            // Only rocks within the far plane are drawn; a far field shows by its marker.
            node.Visible = SpacePos.Distance(rock.Position, anchor) < Far;
            if (!node.Visible)
            {
                continue;
            }
            SpacePos at = rock.Dynamic ? SpacePos.Lerp(rock.PreviousPosition, rock.Position, alpha) : rock.Position;
            Quaternion rotation = rock.Dynamic ? rock.PreviousRotation.Slerp(rock.Rotation, alpha).Normalized() : rock.Rotation;
            node.Transform = new Transform3D(new Basis(rotation), at - anchor);
        }
        PlaceStations(anchor);
        ShowCruise(cruise, anchor, delta);
    }

    /// <summary>A hit that cost hull shakes the view for a moment, harder the more it cost, fading out.</summary>
    private void ShakeOnHit(float delta, bool riding)
    {
        if (_system.LastDamageTick != _shownHitTick)
        {
            _shownHitTick = _system.LastDamageTick;
            if (_shownHitTick >= 0)
            {
                _hitShake = Mathf.Min(0.08f + _system.LastDamage * 0.04f, 0.6f);
                _hitShakeLeft = HitShakeSeconds;
            }
        }
        if (riding)
        {
            // Riding along, the player's own hits do not shake the ridden ship's camera.
            _hitShakeLeft = 0f;
        }
        if (_hitShakeLeft <= 0f)
        {
            return;
        }
        _hitShakeLeft -= delta;
        float strength = _hitShake * Mathf.Max(0f, _hitShakeLeft / HitShakeSeconds) * (Outside ? 3f : 1f);
        _camera.Position += new Vector3(_shake.NextSingle() - 0.5f, _shake.NextSingle() - 0.5f, 0f) * strength;
    }

    /// <summary>
    /// Each cargo pod's model at its place, made when it first shows and freed once it is recovered
    /// or gone; a salvage pod fades out over its last second.
    /// </summary>
    private void PlacePods(SpacePos anchor)
    {
        foreach (CargoPod pod in _system.Pods)
        {
            if (!_pods.TryGetValue(pod, out Node3D? node))
            {
                node = ModelLibrary.Instance("ships/cargo_pod");
                node.Name = "CargoPod";
                AddChild(node);
                _pods[pod] = node;
            }
            node.Visible = SpacePos.Distance(pod.Position, anchor) < Far;
            node.Position = pod.Position - anchor;
            if (pod.ExpiresAt is double gone)
            {
                Fade(node, Mathf.Clamp(1f - (float)(gone - _system.Time), 0f, 1f));
            }
        }
        foreach (CargoPod gone in _pods.Keys.Where(p => !_system.Pods.Contains(p)).ToList())
        {
            _pods[gone].QueueFree();
            _pods.Remove(gone);
        }
    }

    /// <summary>Sets the transparency of every mesh in a model (0 solid, 1 gone).</summary>
    private static void Fade(Node node, float transparency)
    {
        if (node is GeometryInstance3D geometry)
        {
            geometry.Transparency = transparency;
        }
        foreach (Node child in node.GetChildren())
        {
            Fade(child, transparency);
        }
    }

    /// <summary>Each awake AI ship's model, between its last two poses like the player's; made when it wakes and freed when it goes back on rails.</summary>
    private void PlaceAiShips(SpacePos anchor, float alpha)
    {
        foreach (AiShip ai in _system.AiShips)
        {
            if (ai.Ship is not Ship ship)
            {
                if (_aiShips.Remove(ai, out Node3D? asleep))
                {
                    asleep.QueueFree();
                }
                continue;
            }
            if (!_aiShips.TryGetValue(ai, out Node3D? node))
            {
                node = ModelLibrary.Instance("ships/" + ai.Def.Name.ToLowerInvariant());
                node.Name = "AiShip" + ai.Id;
                AddRim(node);
                AddChild(node);
                _aiShips[ai] = node;
            }
            SpacePos at = SpacePos.Lerp(ship.PreviousPosition, ship.Position, alpha);
            node.Visible = SpacePos.Distance(at, anchor) < Far;
            Quaternion rotation = ship.PreviousRotation.Slerp(ship.Rotation, alpha).Normalized();
            node.Transform = new Transform3D(new Basis(rotation).Scaled(Vector3.One * ai.Def.ModelScale), at - anchor);
        }
    }

    /// <summary>The AI ships' rim light (ship_rim.gdshader), made once and shared.</summary>
    private static ShaderMaterial? _rim;

    /// <summary>Puts the rim light over every mesh of an AI ship's model, so its outline shows against black space.</summary>
    private static void AddRim(Node node)
    {
        _rim ??= new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/space/ship_rim.gdshader")
        };
        if (node is GeometryInstance3D mesh)
        {
            mesh.MaterialOverlay = _rim;
        }
        foreach (Node child in node.GetChildren())
        {
            AddRim(child);
        }
    }

    /// <summary>
    /// Each station's model at its place (a station is fixed: it does not orbit or turn), made the
    /// first time it shows, so a station deployed while the player is in space appears.
    /// </summary>
    private void PlaceStations(SpacePos anchor)
    {
        foreach (Station station in _system.Stations)
        {
            if (!_stations.TryGetValue(station, out Node3D? node))
            {
                node = ModelLibrary.Instance("ships/station");
                node.Name = "Station" + station.Planet;
                AddChild(node);
                _stations[station] = node;
            }
            node.Visible = SpacePos.Distance(station.Center, anchor) < Far;
            node.Position = station.Center - anchor;
        }
    }

    /// <summary>
    /// The sun's disc and halo along the star's direction at the sky distance, the disc sized to the
    /// angle the star covers from here (at least <see cref="MinSunAngle"/>; from very close, held
    /// short of filling the view), so it grows as the ship nears it.
    /// </summary>
    private void PlaceSun(double distance, Vector3 toStar)
    {
        float sine = (float)Math.Min(SystemGenerator.StarRadius / Math.Max(distance, 1.0), 0.9);
        float radius = Mathf.Max(sine, Mathf.Sin(MinSunAngle)) * SkyDistance;
        Vector3 at = _camera.Position + toStar * SkyDistance;
        _sunDisc.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * radius), at);
        _sunHalo.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * radius * HaloScale), at);
    }

    /// <summary>
    /// Places a sphere: at its true offset while its limb is within the far plane, else along its
    /// direction at <see cref="FarBodyDistance"/>, scaled by the same factor as its distance, so it
    /// covers the same angle (and at least <see cref="MinPlanetAngle"/>). Directions are worked out in doubles: the offset can be 1e10 m.
    /// </summary>
    private static void PlaceFar(Node3D node, SpacePos center, float radius, SpacePos anchor)
    {
        double distance = SpacePos.Distance(center, anchor);
        double limb = Math.Sqrt(Math.Max(0, distance * distance - (double)radius * radius));
        if (limb < Far * 0.9)
        {
            node.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * radius), center - anchor);
            return;
        }
        // Scaled as a whole toward the camera (radius over distance kept), so the drawn sphere
        // covers the same angle and never reaches the camera however near the planet is. (Sized
        // by the tangent of the angle instead, it outgrew its distance past 45° and swallowed the
        // camera: the planet vanished on approach.)
        Vector3 direction = CruiseDrive.Direction(anchor, center);
        float scaled = Mathf.Max((float)(radius / distance) * FarBodyDistance, Mathf.Sin(MinPlanetAngle) * FarBodyDistance);
        node.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * scaled), direction * FarBodyDistance);
    }

    /// <summary>
    /// The cruise look: dust stretched into streaks along the heading, the stars ahead tinted blue
    /// and behind red, both by the speed; a white flash at engaging and dropping out, after which
    /// the streaks shrink back to dust.
    /// </summary>
    private void ShowCruise(CruiseDrive cruise, SpacePos anchor, float delta)
    {
        bool cruising = cruise.State == CruiseState.Cruising;
        if (cruise.State != _shownCruise)
        {
            bool engaged = cruising;
            bool droppedOut = _shownCruise == CruiseState.Cruising;
            if (engaged || droppedOut)
            {
                _flashLeft = FlashSeconds;
            }
            _shownCruise = cruise.State;
        }
        _flashLeft = Mathf.Max(0f, _flashLeft - delta);
        _flash.Visible = _flashLeft > 0f;
        _flash.Modulate = new Color(1f, 1f, 1f, 0.85f * _flashLeft / FlashSeconds);

        float target = cruising ? (float)Math.Clamp(Math.Log(cruise.Speed / CruiseDrive.MinSpeed) / Math.Log(FullStreakSpeed / CruiseDrive.MinSpeed), 0, 1) : 0f;
        // At engaging the streaks snap to their length; after a drop-out they shrink over half a second.
        _streak = cruising ? Mathf.Max(target, 0.15f) : Mathf.MoveToward(_streak, 0f, delta / StreakFadeSeconds);
        Vector3 heading = cruising ? cruise.Heading : (_streak > 0f ? _lastHeading : Vector3.Forward);
        if (cruising)
        {
            _lastHeading = heading;
            // The dust rushes past at a speed that reads, not the true one (a thousand km a frame would be noise).
            _dustOffset += StreakRush * (0.3f + _streak) * delta;
        }
        else
        {
            _dustOffset = 0;
            _dustAnchor = anchor;
        }
        SpacePos dustAt = new(
            _dustAnchor.X + heading.X * _dustOffset,
            _dustAnchor.Y + heading.Y * _dustOffset,
            _dustAnchor.Z + heading.Z * _dustOffset);
        MoveDust(cruising ? dustAt : anchor, heading, _streak);
        _dustMaterial.AlbedoColor = DustColor.Lerp(StreakColor, _streak);
        TintStars(heading, _streak);
    }

    private Vector3 _lastHeading = Vector3.Forward;
    private double _dustOffset;

    /// <summary>Tints the stars within about 40° of the heading toward blue and those behind toward red, by the streak strength.</summary>
    private void TintStars(Vector3 heading, float strength)
    {
        if (strength <= 0f)
        {
            if (_starsTinted)
            {
                for (int i = 0; i < _starDirections.Length; i++)
                {
                    _stars.Multimesh.SetInstanceColor(i, StarColor);
                }
                _starsTinted = false;
            }
            return;
        }
        float edge = Mathf.Cos(Mathf.DegToRad(40f));
        for (int i = 0; i < _starDirections.Length; i++)
        {
            float along = _starDirections[i].Dot(heading);
            float ahead = Mathf.Clamp((along - edge) / (1f - edge), 0f, 1f);
            float behind = Mathf.Clamp((-along - edge) / (1f - edge), 0f, 1f);
            Color color = StarColor.Lerp(AheadTint, ahead * strength * 0.7f).Lerp(BehindTint, behind * strength * 0.6f);
            _stars.Multimesh.SetInstanceColor(i, color);
        }
        _starsTinted = true;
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
            UseColors = true,
            Mesh = new SphereMesh
            {
                Radius = 1_400f,
                Height = 2_800f,
                RadialSegments = 4,
                Rings = 2
            },
            InstanceCount = 1500
        };
        _starDirections = new Vector3[multi.InstanceCount];
        for (int i = 0; i < multi.InstanceCount; i++)
        {
            Vector3 d = new Vector3(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1).Normalized();
            _starDirections[i] = d;
            multi.SetInstanceTransform(i, new Transform3D(Basis.Identity, d * SkyDistance));
            multi.SetInstanceColor(i, StarColor);
        }
        StandardMaterial3D starMaterial = Unshaded(Colors.White);
        starMaterial.VertexColorUseAsAlbedo = true;
        _stars = new MultiMeshInstance3D
        {
            Name = "Stars",
            Multimesh = multi,
            MaterialOverride = starMaterial,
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
                Size = new Vector3(MoteSize, MoteSize, MoteSize)
            },
            InstanceCount = _dustPoints.Length
        };
        _dustMaterial = Unshaded(DustColor);
        _dust = new MultiMeshInstance3D
        {
            Name = "Dust",
            Multimesh = multi,
            MaterialOverride = _dustMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_dust);
    }

    /// <summary>
    /// Places each mote at its point in space, wrapped into the dust cube centered on the ship,
    /// stretched along the heading into a streak by the streak strength (0: a plain mote).
    /// </summary>
    private void MoveDust(SpacePos anchor, Vector3 heading, float streak)
    {
        Basis basis = Basis.Identity;
        if (streak > 0f)
        {
            Vector3 up = Mathf.Abs(heading.Dot(Vector3.Up)) > 0.99f ? Vector3.Back : Vector3.Up;
            float length = MoteSize + streak * StreakLength;
            basis = Basis.LookingAt(heading, up) * Basis.FromScale(new Vector3(1f, 1f, length / MoteSize));
        }
        for (int i = 0; i < _dustPoints.Length; i++)
        {
            Vector3 p = _dustPoints[i];
            var offset = new Vector3((float)Wrap(p.X - anchor.X), (float)Wrap(p.Y - anchor.Y), (float)Wrap(p.Z - anchor.Z));
            _dust.Multimesh.SetInstanceTransform(i, new Transform3D(basis, offset));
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
