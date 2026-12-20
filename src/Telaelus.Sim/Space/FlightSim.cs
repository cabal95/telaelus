using System;
using System.Collections.Generic;
using System.Diagnostics;
using Box3D;
using Godot;
using static Box3D.Box3D;

namespace Telaelus.Sim.Space;

// PROTOTYPE (throwaway, branch prototype/space-flight): a ship flown in 3D over Box3D's
// double-precision world, a wingman following orders, an asteroid field, and a mesh station,
// all placed 1e8 m from the origin to exercise large coordinates.

/// <summary>A position in double precision.</summary>
public readonly record struct PosD(double X, double Y, double Z)
{
    public static Vector3 operator -(PosD a, PosD b)
    {
        return new Vector3((float)(a.X - b.X), (float)(a.Y - b.Y), (float)(a.Z - b.Z));
    }

    public static PosD operator +(PosD a, Vector3 v)
    {
        return new PosD(a.X + v.X, a.Y + v.Y, a.Z + v.Z);
    }

    public static PosD Lerp(PosD a, PosD b, double t)
    {
        return new PosD(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
    }

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
}

/// <summary>The pilot's input for one tick, in the ship's own frame (x right, y up, -z forward).</summary>
public struct ShipIntent
{
    /// <summary>Thrust, each axis -1 to 1.</summary>
    public Vector3 Thrust;

    /// <summary>Turn rate asked for: x pitch, y yaw, z roll, each -1 to 1.</summary>
    public Vector3 Turn;

    public bool Boost;
    public bool Fire;
}

public enum WingmanOrder
{
    Follow,
    Hold,
}

public enum BodyKind
{
    Ship,
    Wingman,
    Rock,
    Station,
}

/// <summary>A body as the presentation sees it: the last two poses and its shape.</summary>
public sealed class SpaceBody
{
    internal b3BodyId Id;
    public BodyKind Kind { get; init; }
    public bool Dynamic { get; init; }
    public PosD Position { get; internal set; }
    public Quaternion Rotation { get; internal set; } = Quaternion.Identity;
    public PosD PreviousPosition { get; internal set; }
    public Quaternion PreviousRotation { get; internal set; } = Quaternion.Identity;
    public Vector3 Velocity { get; internal set; }

    /// <summary>For rocks: the hull's points, an icosahedron's 12 vertices pushed in and stretched.</summary>
    public Vector3[] Points { get; init; } = Array.Empty<Vector3>();

    /// <summary>For boxes (ships): half extents.</summary>
    public Vector3 HalfExtents { get; init; }
}

public sealed unsafe class FlightSim : IDisposable
{
    public const double SystemOffset = 1e8;
    public const float Tick = 1f / 30f;

    private const float MaxSpeed = 120f;
    private const float BoostSpeed = 300f;
    private const float ForwardAccel = 30f;
    private const float SideAccel = 18f;
    private const float BoostAccel = 60f;
    private const float MaxTurnRate = 1.6f;
    private const float MaxRollRate = 2.4f;
    private const float AngularAccel = 6f;

    private static readonly object WorldTable = new();
    private readonly b3WorldId _world;
    private readonly List<SpaceBody> _bodies = new();
    private readonly Dictionary<b3BodyId, SpaceBody> _byId = new();
    private readonly List<GCHandleArrays> _pinned = new();
    private readonly Stopwatch _watch = new();

    public FlightSim(int seed)
    {
        b3WorldDef def = b3DefaultWorldDef();
        def.gravity = new b3Vec3 { x = 0, y = 0, z = 0 };
        // Box3D keeps worlds in a global table: creating and destroying them is not thread-safe.
        lock (WorldTable)
        {
            _world = b3CreateWorldDoublePrecision(&def);
        }
        var origin = new PosD(SystemOffset, 0, SystemOffset);

        Ship = AddBox(BodyKind.Ship, origin, new Vector3(1.5f, 0.6f, 3f), density: 80f);
        Wingman = AddBox(BodyKind.Wingman, origin + new Vector3(-14f, 2f, 10f), new Vector3(1.2f, 0.5f, 2.4f), density: 80f);

        var random = new Random(seed);
        PosD field = origin + new Vector3(0f, 0f, -700f);
        for (int i = 0; i < 400; i++)
        {
            Vector3 at = RandomInBall(random) * 550f;
            float size = 3f + MathF.Pow(random.NextSingle(), 3f) * 30f;
            AddRock(random, field + at, size, dynamic: size < 14f);
        }
        AddStation(origin + new Vector3(260f, -20f, -160f), ringRadius: 90f, tubeRadius: 10f);
        Snapshot();
        Snapshot();
    }

    public SpaceBody Ship { get; }
    public SpaceBody Wingman { get; }
    public IReadOnlyList<SpaceBody> Bodies => _bodies;

    /// <summary>The station's triangles, in its own frame, for drawing.</summary>
    public Vector3[] StationVertices { get; private set; } = Array.Empty<Vector3>();
    public int[] StationIndices { get; private set; } = Array.Empty<int>();

    public ShipIntent Intent;
    public bool Assist { get; set; } = true;
    public WingmanOrder Order { get; set; } = WingmanOrder.Follow;
    public double LastStepMs { get; private set; }
    public long Ticks { get; private set; }

    /// <summary>The last ray fired: from, to, and whether it hit.</summary>
    public (PosD From, PosD To, bool Hit)? LastShot { get; private set; }

    private PosD _holdAt;

    public void Step()
    {
        _watch.Restart();
        FlyShip();
        FlyWingman();
        if (Intent.Fire)
        {
            FireRay();
        }
        b3World_Step(_world, Tick, 4);
        Snapshot();
        Ticks++;
        LastStepMs = _watch.Elapsed.TotalMilliseconds;
    }

    private void FlyShip()
    {
        Quaternion q = Ship.Rotation;
        Vector3 localVelocity = q.Inverse() * Ship.Velocity;
        float cap = Intent.Boost ? BoostSpeed : MaxSpeed;
        Vector3 accel = Vector3.Zero;
        Vector3 limits = new(SideAccel, SideAccel, Intent.Boost ? BoostAccel : ForwardAccel);
        for (int axis = 0; axis < 3; axis++)
        {
            float input = Intent.Thrust[axis];
            float limit = limits[axis];
            if (Assist)
            {
                // Flight assist: thrust toward the asked speed on each axis, braking to stop when no input.
                float target = input * cap;
                accel[axis] = Math.Clamp((target - localVelocity[axis]) / Tick, -limit, limit);
            }
            else
            {
                accel[axis] = input * limit;
            }
        }
        float mass = b3Body_GetMass(Ship.Id);
        b3Body_ApplyForceToCenter(Ship.Id, ToVec(q * accel * mass), true);

        Vector3 localSpin = q.Inverse() * ToGodot(b3Body_GetAngularVelocity(Ship.Id));
        Vector3 rates = new(MaxTurnRate, MaxTurnRate, MaxRollRate);
        Vector3 angularAccel = Vector3.Zero;
        for (int axis = 0; axis < 3; axis++)
        {
            float input = Intent.Turn[axis];
            angularAccel[axis] = Assist
                ? Math.Clamp((input * rates[axis] - localSpin[axis]) / (Tick * 4f), -AngularAccel, AngularAccel)
                : input * AngularAccel;
        }
        ApplyAngularAccel(Ship, angularAccel);
    }

    private void FlyWingman()
    {
        if (Order == WingmanOrder.Hold && _holdAt == default)
        {
            _holdAt = Wingman.Position;
        }
        if (Order == WingmanOrder.Follow)
        {
            _holdAt = default;
        }
        PosD target = Order == WingmanOrder.Follow ? Ship.Position + Ship.Rotation * new Vector3(-14f, 2f, 10f) : _holdAt;
        Vector3 targetVelocity = Order == WingmanOrder.Follow ? Ship.Velocity : Vector3.Zero;
        Vector3 accel = (target - Wingman.Position) * 1.2f + (targetVelocity - Wingman.Velocity) * 2.2f;
        accel = accel.LimitLength(45f);
        b3Body_ApplyForceToCenter(Wingman.Id, ToVec(accel * b3Body_GetMass(Wingman.Id)), true);

        // Turn to match the ship's heading (following) or keep still (holding).
        Quaternion goal = Order == WingmanOrder.Follow ? Ship.Rotation : Wingman.Rotation;
        Quaternion error = (goal * Wingman.Rotation.Inverse()).Normalized();
        if (error.W < 0)
        {
            error = -error;
        }
        Vector3 axisAngle = new Vector3(error.X, error.Y, error.Z) * 2f;
        Vector3 spin = ToGodot(b3Body_GetAngularVelocity(Wingman.Id));
        Vector3 worldAccel = (axisAngle * 6f - spin * 4f).LimitLength(AngularAccel);
        ApplyAngularAccel(Wingman, Wingman.Rotation.Inverse() * worldAccel);
    }

    // Applies an angular acceleration given in the body's frame, as a world torque through its inertia.
    private void ApplyAngularAccel(SpaceBody body, Vector3 local)
    {
        float m = b3Body_GetMass(body.Id);
        Vector3 e = body.HalfExtents * 2f;
        var inertia = new Vector3(m / 12f * (e.Y * e.Y + e.Z * e.Z), m / 12f * (e.X * e.X + e.Z * e.Z), m / 12f * (e.X * e.X + e.Y * e.Y));
        b3Body_ApplyTorque(body.Id, ToVec(body.Rotation * (local * inertia)), true);
    }

    private void FireRay()
    {
        Vector3 forward = Ship.Rotation * new Vector3(0, 0, -1);
        PosD from = Ship.Position + forward * 4f;
        Vector3 translation = forward * 2000f;
        b3RayResult result = b3World_CastRayClosest(_world, ToPos(from), ToVec(translation), b3DefaultQueryFilter());
        if (result.hit)
        {
            b3BodyId hitBody = b3Shape_GetBody(result.shapeId);
            if (_byId.TryGetValue(hitBody, out SpaceBody? body) && body.Dynamic)
            {
                b3Body_ApplyLinearImpulse(hitBody, ToVec(forward * 400f * b3Body_GetMass(hitBody) / 100f), result.point, true);
            }
            LastShot = (from, new PosD(result.point.x, result.point.y, result.point.z), true);
        }
        else
        {
            LastShot = (from, from + translation, false);
        }
    }

    private void Snapshot()
    {
        foreach (SpaceBody body in _bodies)
        {
            body.PreviousPosition = body.Position;
            body.PreviousRotation = body.Rotation;
            b3WorldTransform t = b3Body_GetTransform(body.Id);
            body.Position = new PosD(t.p.x, t.p.y, t.p.z);
            body.Rotation = new Quaternion(t.q.v.x, t.q.v.y, t.q.v.z, t.q.s);
            body.Velocity = body.Dynamic ? ToGodot(b3Body_GetLinearVelocity(body.Id)) : Vector3.Zero;
        }
    }

    private SpaceBody AddBox(BodyKind kind, PosD at, Vector3 half, float density)
    {
        b3BodyDef def = b3DefaultBodyDef();
        def.type = b3BodyType.b3_dynamicBody;
        def.position = ToPos(at);
        b3BodyId id = b3CreateBody(_world, &def);
        b3ShapeDef shape = b3DefaultShapeDef();
        shape.density = density;
        b3BoxHull box = b3MakeBoxHull(half.X, half.Y, half.Z);
        b3CreateHullShape(id, &shape, &box.@base);
        var body = new SpaceBody { Id = id, Kind = kind, Dynamic = true, HalfExtents = half };
        Register(body);
        return body;
    }

    private void AddRock(Random random, PosD at, float size, bool dynamic)
    {
        Vector3 stretch = new(0.7f + random.NextSingle() * 0.6f, 0.6f + random.NextSingle() * 0.5f, 0.7f + random.NextSingle() * 0.6f);
        Vector3[] points = Icosahedron();
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = points[i] * size * (0.86f + random.NextSingle() * 0.14f) * stretch;
        }
        b3Vec3* raw = stackalloc b3Vec3[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            raw[i] = ToVec(points[i]);
        }
        b3HullData* hull = b3CreateHull(raw, points.Length, points.Length);
        if (hull is null)
        {
            return;
        }
        b3BodyDef def = b3DefaultBodyDef();
        def.type = dynamic ? b3BodyType.b3_dynamicBody : b3BodyType.b3_staticBody;
        def.position = ToPos(at);
        Vector3 axis = RandomInBall(random).Normalized();
        Quaternion rotation = new(axis, random.NextSingle() * MathF.Tau);
        def.rotation = new b3Quat { v = new b3Vec3 { x = rotation.X, y = rotation.Y, z = rotation.Z }, s = rotation.W };
        if (dynamic)
        {
            Vector3 spin = RandomInBall(random) * 0.4f;
            def.angularVelocity = ToVec(spin);
            def.linearVelocity = ToVec(RandomInBall(random) * 2f);
        }
        b3BodyId id = b3CreateBody(_world, &def);
        b3ShapeDef shape = b3DefaultShapeDef();
        shape.density = 30f;
        b3CreateHullShape(id, &shape, hull);
        b3DestroyHull(hull);
        Register(new SpaceBody { Id = id, Kind = BodyKind.Rock, Dynamic = dynamic, Points = points });
    }

    private void AddStation(PosD at, float ringRadius, float tubeRadius)
    {
        const int ring = 48, tube = 12;
        var vertices = new Vector3[ring * tube];
        var indices = new int[ring * tube * 6];
        for (int i = 0; i < ring; i++)
        {
            float a = MathF.Tau * i / ring;
            for (int j = 0; j < tube; j++)
            {
                float b = MathF.Tau * j / tube;
                float r = ringRadius + tubeRadius * MathF.Cos(b);
                vertices[i * tube + j] = new Vector3(r * MathF.Cos(a), tubeRadius * MathF.Sin(b), r * MathF.Sin(a));
                int i1 = (i + 1) % ring, j1 = (j + 1) % tube, k = (i * tube + j) * 6;
                indices[k] = i * tube + j;
                indices[k + 1] = i1 * tube + j;
                indices[k + 2] = i1 * tube + j1;
                indices[k + 3] = i * tube + j;
                indices[k + 4] = i1 * tube + j1;
                indices[k + 5] = i * tube + j1;
            }
        }
        StationVertices = vertices;
        StationIndices = indices;

        // Box3D keeps a reference to the mesh data, so it lives as long as the sim.
        var vecs = new b3Vec3[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            vecs[i] = ToVec(vertices[i]);
        }
        var pins = new GCHandleArrays(vecs, indices);
        _pinned.Add(pins);
        b3MeshDef meshDef = default;
        meshDef.vertices = (b3Vec3*)pins.Vertices;
        meshDef.stride = (nuint)sizeof(b3Vec3);
        meshDef.indices = (int*)pins.Indices;
        meshDef.vertexCount = vertices.Length;
        meshDef.triangleCount = indices.Length / 3;
        meshDef.weldTolerance = 0.01f;
        b3MeshData* mesh = b3CreateMesh(&meshDef, null, 0);
        b3BodyDef def = b3DefaultBodyDef();
        def.position = ToPos(at);
        b3BodyId id = b3CreateBody(_world, &def);
        b3ShapeDef shape = b3DefaultShapeDef();
        b3CreateMeshShape(id, &shape, mesh, new b3Vec3 { x = 1, y = 1, z = 1 });
        Register(new SpaceBody { Id = id, Kind = BodyKind.Station, Dynamic = false });
    }

    private void Register(SpaceBody body)
    {
        _bodies.Add(body);
        _byId[body.Id] = body;
    }

    private static Vector3[] Icosahedron()
    {
        float t = (1f + MathF.Sqrt(5f)) / 2f;
        var v = new Vector3[]
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (int i = 0; i < v.Length; i++)
        {
            v[i] = v[i].Normalized();
        }
        return v;
    }

    /// <summary>The 20 faces of <see cref="Icosahedron"/>, for drawing a rock.</summary>
    public static readonly int[] IcosahedronFaces =
    {
        0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
        1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
        3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
        4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
    };

    private static Vector3 RandomInBall(Random random)
    {
        while (true)
        {
            var v = new Vector3(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1);
            if (v.LengthSquared() <= 1f)
            {
                return v;
            }
        }
    }

    private static b3Vec3 ToVec(Vector3 v)
    {
        return new b3Vec3 { x = v.X, y = v.Y, z = v.Z };
    }

    private static b3Pos ToPos(PosD p)
    {
        return new b3Pos { x = p.X, y = p.Y, z = p.Z };
    }

    private static Vector3 ToGodot(b3Vec3 v)
    {
        return new Vector3(v.x, v.y, v.z);
    }

    public void Dispose()
    {
        lock (WorldTable)
        {
            b3DestroyWorld(_world);
        }
        foreach (GCHandleArrays pins in _pinned)
        {
            pins.Dispose();
        }
    }

    private sealed class GCHandleArrays : IDisposable
    {
        private System.Runtime.InteropServices.GCHandle _vertices;
        private System.Runtime.InteropServices.GCHandle _indices;

        public GCHandleArrays(b3Vec3[] vertices, int[] indices)
        {
            _vertices = System.Runtime.InteropServices.GCHandle.Alloc(vertices, System.Runtime.InteropServices.GCHandleType.Pinned);
            _indices = System.Runtime.InteropServices.GCHandle.Alloc(indices, System.Runtime.InteropServices.GCHandleType.Pinned);
        }

        public IntPtr Vertices => _vertices.AddrOfPinnedObject();
        public IntPtr Indices => _indices.AddrOfPinnedObject();

        public void Dispose()
        {
            _vertices.Free();
            _indices.Free();
        }
    }
}
