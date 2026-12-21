using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Presentation.Space;

/// <summary>
/// What lasers look like (space.md, "The space views"): bolts as short glowing streaks (a Scout's
/// cyan, a Patrol's red), a flash at the muzzle, a spark where a bolt lands, and a destroyed ship's
/// flash and tumbling debris. Presentation only: none of it is in the sim.
/// </summary>
public partial class LaserView : Node3D
{
    /// <summary>A bolt's streak (m): long enough to read at speed, short enough to stay a bolt.</summary>
    private const float StreakLength = 20f;

    /// <summary>A streak's thickness (m): a bolt flying away from the camera is seen end on, so it needs body to show.</summary>
    private const float StreakWidth = 0.9f;

    /// <summary>Most bolts of each color drawn at once.</summary>
    private const int MostBolts = 512;

    private const float MuzzleSeconds = 0.07f;
    private const float SparkSeconds = 0.3f;
    private const float FlashSeconds = 0.6f;
    private const float DebrisSeconds = 3f;
    private const int DebrisPieces = 7;

    public static readonly Color ScoutColor = new(0.35f, 0.95f, 1f);
    public static readonly Color PatrolColor = new(1f, 0.3f, 0.22f);
    private static readonly Color SparkColor = new(1f, 0.85f, 0.55f);
    private static readonly Color FlashColor = new(1f, 0.75f, 0.4f);
    private static readonly Color DebrisColor = new(0.22f, 0.23f, 0.26f);

    private StarSystem _system = null!;
    private MultiMeshInstance3D _scoutBolts = null!;
    private MultiMeshInstance3D _patrolBolts = null!;
    private SphereMesh _ball = null!;
    private readonly List<Flare> _flares = new();
    private readonly List<Piece> _debris = new();
    private readonly Random _random = new(5);
    private long _seenEffect;

    /// <summary>A short-lived glow: a muzzle flash riding its ship's nose, a spark, or a destroyed ship's flash.</summary>
    private sealed class Flare
    {
        public required MeshInstance3D Node { get; init; }
        public required SpacePos At { get; set; }
        public required float Seconds { get; init; }
        public required float From { get; init; }
        public required float To { get; init; }
        public int RidesOn { get; init; } = Blackboard.NoTarget;

        /// <summary>Where on the ship it rides (its muzzle), in the ship's frame.</summary>
        public Vector3 Local { get; init; }
        public float Age;
    }

    /// <summary>A tumbling piece of a destroyed ship.</summary>
    private sealed class Piece
    {
        public required MeshInstance3D Node { get; init; }
        public required SpacePos At { get; set; }
        public required Vector3 Velocity { get; init; }
        public required Vector3 Axis { get; init; }
        public required float Spin { get; init; }
        public float Age;
    }

    /// <summary>Bolts drawn last frame, each color (for the snapshot).</summary>
    public int BoltsShown { get; private set; }

    public void Bind(StarSystem system)
    {
        _system = system;
        _seenEffect = system.Effects.Count > 0 ? system.Effects[^1].Seq : 0;
    }

    public override void _Ready()
    {
        _scoutBolts = MakeBolts(ScoutColor);
        _patrolBolts = MakeBolts(PatrolColor);
        _ball = new SphereMesh
        {
            Radius = 1f,
            Height = 2f,
            RadialSegments = 24,
            Rings = 12
        };
    }

    private MultiMeshInstance3D MakeBolts(Color color)
    {
        var node = new MultiMeshInstance3D
        {
            Multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = new BoxMesh
                {
                    Size = new Vector3(StreakWidth, StreakWidth, StreakLength),
                    Material = Glow(color)
                },
                InstanceCount = MostBolts,
                VisibleInstanceCount = 0
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(node);
        return node;
    }

    private static StandardMaterial3D Glow(Color color)
    {
        return new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = color,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add
        };
    }

    /// <summary>The color of a shooter's bolts: a Scout's cyan, anything else's red.</summary>
    private Color ColorOf(int owner)
    {
        int id = owner - 1;
        bool scout = owner == Blackboard.PlayerTarget
            || id >= 0 && id < _system.AiShips.Count && _system.AiShips[id].Def.Name == ShipDef.Scout.Name;
        return scout ? ScoutColor : PatrolColor;
    }

    /// <summary>The ship a target id names, if it has a body.</summary>
    private Ship? ShipOf(int target)
    {
        if (target == Blackboard.PlayerTarget)
        {
            return _system.Ship;
        }
        int id = target - 1;
        return id >= 0 && id < _system.AiShips.Count ? _system.AiShips[id].Ship : null;
    }

    public void Sync(SpacePos anchor, float alpha, float delta)
    {
        TakeEffects();
        PlaceBolts(anchor, alpha);
        PlaceFlares(anchor, alpha, delta);
        PlaceDebris(anchor, delta);
    }

    private void TakeEffects()
    {
        foreach (SpaceEffect effect in _system.Effects)
        {
            if (effect.Seq <= _seenEffect)
            {
                continue;
            }
            _seenEffect = effect.Seq;
            switch (effect.Kind)
            {
                case SpaceEffectKind.Shot:
                    AddFlare(effect.Position, ColorOf(effect.Owner), MuzzleSeconds, 1.2f, 0.6f, effect.Owner);
                    break;
                case SpaceEffectKind.Hit:
                    AddFlare(effect.Position, SparkColor, SparkSeconds, 1.2f, 4f);
                    break;
                case SpaceEffectKind.Destroyed:
                    AddFlare(effect.Position, FlashColor, FlashSeconds, 6f, 26f);
                    AddDebris(effect.Position);
                    break;
            }
        }
    }

    private void AddFlare(SpacePos at, Color color, float seconds, float from, float to, int ridesOn = Blackboard.NoTarget)
    {
        var node = new MeshInstance3D
        {
            Mesh = _ball,
            MaterialOverride = Glow(color),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(node);
        // A muzzle flash keeps its place on the gun that fired, as the ship moves on.
        Vector3 local = ridesOn != Blackboard.NoTarget && ShipOf(ridesOn) is Ship shooter
            ? shooter.Rotation.Inverse() * (at - shooter.Position)
            : Vector3.Zero;
        _flares.Add(new Flare
        {
            Node = node,
            At = at,
            Seconds = seconds,
            From = from,
            To = to,
            RidesOn = ridesOn,
            Local = local
        });
    }

    private void AddDebris(SpacePos at)
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = DebrisColor,
            Metallic = 0.6f,
            Roughness = 0.5f
        };
        for (int i = 0; i < DebrisPieces; i++)
        {
            float size = 0.6f + (float)_random.NextDouble() * 1.2f;
            var node = new MeshInstance3D
            {
                Mesh = new BoxMesh
                {
                    Size = new Vector3(size, size * 0.4f, size * 0.8f),
                    Material = material
                }
            };
            AddChild(node);
            Vector3 direction = new Vector3(Signed(), Signed(), Signed()).Normalized();
            _debris.Add(new Piece
            {
                Node = node,
                At = at,
                Velocity = direction * (20f + (float)_random.NextDouble() * 40f),
                Axis = new Vector3(Signed(), Signed(), Signed()).Normalized(),
                Spin = 2f + (float)_random.NextDouble() * 5f
            });
        }
    }

    private float Signed()
    {
        return (float)_random.NextDouble() * 2f - 1f;
    }

    /// <summary>Each bolt between its last two positions, along its velocity, in its shooter's color.</summary>
    private void PlaceBolts(SpacePos anchor, float alpha)
    {
        int scout = 0;
        int patrol = 0;
        foreach (Bolt bolt in _system.Bolts)
        {
            SpacePos at = SpacePos.Lerp(bolt.PreviousPosition, bolt.Position, alpha);
            Vector3 along = bolt.Velocity.Normalized();
            Vector3 up = Mathf.Abs(along.Dot(Vector3.Up)) > 0.99f ? Vector3.Back : Vector3.Up;
            var transform = new Transform3D(Basis.LookingAt(along, up), at - anchor);
            bool cyan = ColorOf(bolt.Owner) == ScoutColor;
            MultiMesh mesh = cyan ? _scoutBolts.Multimesh : _patrolBolts.Multimesh;
            ref int count = ref cyan ? ref scout : ref patrol;
            if (count < MostBolts)
            {
                mesh.SetInstanceTransform(count, transform);
                count++;
            }
        }
        _scoutBolts.Multimesh.VisibleInstanceCount = scout;
        _patrolBolts.Multimesh.VisibleInstanceCount = patrol;
        BoltsShown = scout + patrol;
    }

    /// <summary>Flares grow and fade over their time; a muzzle flash rides its ship's nose.</summary>
    private void PlaceFlares(SpacePos anchor, float alpha, float delta)
    {
        for (int i = _flares.Count - 1; i >= 0; i--)
        {
            Flare flare = _flares[i];
            flare.Age += delta;
            if (flare.Age >= flare.Seconds)
            {
                flare.Node.QueueFree();
                _flares.RemoveAt(i);
                continue;
            }
            if (flare.RidesOn != Blackboard.NoTarget && ShipOf(flare.RidesOn) is Ship ship)
            {
                SpacePos center = SpacePos.Lerp(ship.PreviousPosition, ship.Position, alpha);
                Quaternion rotation = ship.PreviousRotation.Slerp(ship.Rotation, alpha).Normalized();
                flare.At = center + rotation * flare.Local;
            }
            float t = flare.Age / flare.Seconds;
            flare.Node.Position = flare.At - anchor;
            flare.Node.Scale = Vector3.One * Mathf.Lerp(flare.From, flare.To, t);
            flare.Node.Transparency = t;
        }
    }

    /// <summary>Debris drifts and tumbles from where its ship broke apart, fading out.</summary>
    private void PlaceDebris(SpacePos anchor, float delta)
    {
        for (int i = _debris.Count - 1; i >= 0; i--)
        {
            Piece piece = _debris[i];
            piece.Age += delta;
            if (piece.Age >= DebrisSeconds)
            {
                piece.Node.QueueFree();
                _debris.RemoveAt(i);
                continue;
            }
            piece.At += piece.Velocity * delta;
            piece.Node.Position = piece.At - anchor;
            piece.Node.Rotate(piece.Axis, piece.Spin * delta);
            piece.Node.Transparency = Mathf.Max(0f, piece.Age / DebrisSeconds * 2f - 1f);
        }
    }
}
