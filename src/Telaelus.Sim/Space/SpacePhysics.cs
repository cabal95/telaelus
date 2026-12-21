using System;
using System.Collections.Generic;
using Box3D;
using Godot;
using static Box3D.Box3D;

namespace Telaelus.Sim.Space;

/// <summary>
/// One physics world (Box3D, double-precision positions), the only code that names Box3D types.
/// Bodies are handles (ints); positions are <see cref="SpacePos"/>, rotations and velocities Godot
/// math types. A star system owns one. See docs/blueprints/space.md.
/// </summary>
public sealed unsafe class SpacePhysics : IDisposable
{
    /// <summary>
    /// Box3D keeps every world in one global table, so creating or destroying two worlds at once
    /// corrupts it. Stepping separate worlds on separate threads is safe.
    /// </summary>
    private static readonly object WorldTable = new();

    /// <summary>The fastest any body may move, well above the ship's top speed (Box3D's default is lower).</summary>
    private const float MaxLinearSpeed = 2000f;

    private readonly b3WorldId _world;
    private readonly List<b3BodyId> _bodies = new();
    private bool _disposed;

    public SpacePhysics()
    {
        b3WorldDef def = b3DefaultWorldDef();
        def.gravity = new b3Vec3 { x = 0, y = 0, z = 0 };
        def.maximumLinearSpeed = MaxLinearSpeed;
        lock (WorldTable)
        {
            _world = b3CreateWorldDoublePrecision(&def);
        }
    }

    /// <summary>A static sphere (a planet).</summary>
    public int AddStaticSphere(SpacePos at, float radius)
    {
        b3BodyDef def = b3DefaultBodyDef();
        def.type = b3BodyType.b3_staticBody;
        def.position = ToPos(at);
        b3BodyId id = b3CreateBody(_world, &def);
        b3ShapeDef shape = b3DefaultShapeDef();
        var sphere = new b3Sphere { center = new b3Vec3 { x = 0, y = 0, z = 0 }, radius = radius };
        b3CreateSphereShape(id, &shape, &sphere);
        return Register(id);
    }

    /// <summary>
    /// A dynamic box (a ship). A bullet uses continuous collision against other moving bodies too,
    /// for a body fast enough to pass through one in a tick. Dynamic boxes never sleep.
    /// </summary>
    public int AddDynamicBox(SpacePos at, Quaternion rotation, Vector3 halfExtents, float density, bool bullet, bool hitEvents = false)
    {
        b3BodyDef def = b3DefaultBodyDef();
        def.type = b3BodyType.b3_dynamicBody;
        def.position = ToPos(at);
        def.rotation = ToQuat(rotation);
        def.isBullet = bullet;
        def.enableSleep = false;
        b3BodyId id = b3CreateBody(_world, &def);
        b3ShapeDef shape = b3DefaultShapeDef();
        shape.density = density;
        shape.enableHitEvents = hitEvents;
        b3BoxHull box = b3MakeBoxHull(halfExtents.X, halfExtents.Y, halfExtents.Z);
        b3CreateHullShape(id, &shape, &box.@base);
        return Register(id);
    }

    /// <summary>A convex hull around the points (a rock), static or dynamic; -1 when the points make no hull.</summary>
    public int AddHull(SpacePos at, Quaternion rotation, Vector3[] points, float density, bool dynamic, Vector3 velocity, Vector3 spin)
    {
        b3Vec3* raw = stackalloc b3Vec3[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            raw[i] = ToVec(points[i]);
        }
        b3HullData* hull = b3CreateHull(raw, points.Length, points.Length);
        if (hull is null)
        {
            return -1;
        }
        b3BodyDef def = b3DefaultBodyDef();
        def.type = dynamic ? b3BodyType.b3_dynamicBody : b3BodyType.b3_staticBody;
        def.position = ToPos(at);
        def.rotation = ToQuat(rotation);
        if (dynamic)
        {
            def.linearVelocity = ToVec(velocity);
            def.angularVelocity = ToVec(spin);
        }
        b3BodyId id = b3CreateBody(_world, &def);
        b3ShapeDef shape = b3DefaultShapeDef();
        shape.density = density;
        b3CreateHullShape(id, &shape, hull);
        b3DestroyHull(hull);
        return Register(id);
    }

    /// <summary>Removes a body; its handle is not reused.</summary>
    public void Remove(int body)
    {
        b3DestroyBody(_bodies[body]);
        _bodies[body] = default;
    }

    public (SpacePos Position, Quaternion Rotation) GetPose(int body)
    {
        b3WorldTransform t = b3Body_GetTransform(_bodies[body]);
        return (new SpacePos(t.p.x, t.p.y, t.p.z), new Quaternion(t.q.v.x, t.q.v.y, t.q.v.z, t.q.s).Normalized());
    }

    public void SetPose(int body, SpacePos position, Quaternion rotation)
    {
        b3Body_SetTransform(_bodies[body], ToPos(position), ToQuat(rotation));
    }

    public Vector3 GetVelocity(int body)
    {
        return ToGodot(b3Body_GetLinearVelocity(_bodies[body]));
    }

    public void SetVelocity(int body, Vector3 velocity)
    {
        b3Body_SetLinearVelocity(_bodies[body], ToVec(velocity));
    }

    /// <summary>Angular velocity, in world axes, radians a second.</summary>
    public Vector3 GetSpin(int body)
    {
        return ToGodot(b3Body_GetAngularVelocity(_bodies[body]));
    }

    public void SetSpin(int body, Vector3 spin)
    {
        b3Body_SetAngularVelocity(_bodies[body], ToVec(spin));
    }

    public float GetMass(int body)
    {
        return b3Body_GetMass(_bodies[body]);
    }

    /// <summary>A force through the center of mass for the next step, in world axes (newtons).</summary>
    public void ApplyForce(int body, Vector3 force)
    {
        b3Body_ApplyForceToCenter(_bodies[body], ToVec(force), true);
    }

    /// <summary>A torque for the next step, in world axes (newton meters).</summary>
    public void ApplyTorque(int body, Vector3 torque)
    {
        b3Body_ApplyTorque(_bodies[body], ToVec(torque), true);
    }

    /// <summary>Advances the world by dt seconds in the given number of sub-steps.</summary>
    public void Step(float dt, int subSteps)
    {
        b3World_Step(_world, dt, subSteps);
    }

    /// <summary>
    /// The last step's hits on a body that reports them (<c>hitEvents</c>): the other body of each
    /// and how fast the two closed along the contact's normal (m/s). Box3D reports a hit once, as a
    /// contact begins, when it closes faster than the world's threshold.
    /// </summary>
    public List<(int Other, float Speed)> HitsOn(int body)
    {
        var hits = new List<(int, float)>();
        b3ContactEvents events = b3World_GetContactEvents(_world);
        b3BodyId self = _bodies[body];
        for (int i = 0; i < events.hitCount; i++)
        {
            b3ContactHitEvent hit = events.hitEvents[i];
            b3BodyId a = b3Shape_GetBody(hit.shapeIdA);
            b3BodyId b = b3Shape_GetBody(hit.shapeIdB);
            b3BodyId other = a.Equals(self) ? b : b.Equals(self) ? a : default;
            if (!a.Equals(self) && !b.Equals(self))
            {
                continue;
            }
            hits.Add((_bodies.FindIndex(id => id.Equals(other)), hit.approachSpeed));
        }
        return hits;
    }

    /// <summary>The closest body a ray from a point along an offset hits, and where; null when none.</summary>
    public (int Body, SpacePos Point)? CastRay(SpacePos from, Vector3 translation)
    {
        b3RayResult result = b3World_CastRayClosest(_world, ToPos(from), ToVec(translation), b3DefaultQueryFilter());
        if (!result.hit)
        {
            return null;
        }
        b3BodyId hit = b3Shape_GetBody(result.shapeId);
        int handle = _bodies.FindIndex(id => id.Equals(hit));
        return (handle, new SpacePos(result.point.x, result.point.y, result.point.z));
    }

    private int Register(b3BodyId id)
    {
        _bodies.Add(id);
        return _bodies.Count - 1;
    }

    private static b3Vec3 ToVec(Vector3 v)
    {
        return new b3Vec3 { x = v.X, y = v.Y, z = v.Z };
    }

    private static b3Pos ToPos(SpacePos p)
    {
        return new b3Pos { x = p.X, y = p.Y, z = p.Z };
    }

    private static b3Quat ToQuat(Quaternion q)
    {
        return new b3Quat { v = new b3Vec3 { x = q.X, y = q.Y, z = q.Z }, s = q.W };
    }

    private static Vector3 ToGodot(b3Vec3 v)
    {
        return new Vector3(v.x, v.y, v.z);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        lock (WorldTable)
        {
            b3DestroyWorld(_world);
        }
    }
}
