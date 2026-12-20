using System;
using System.Collections.Generic;
using Godot;

namespace Telaelus.Sim.Space;

/// <summary>
/// One solar system's simulation: a physics world with the system's planet and rocks, and the
/// player's ship while it is in space. It flies the ship from <see cref="Intent"/> with flight
/// assist always on. Its contents come from a seed (<see cref="SystemGenerator"/>). See
/// docs/blueprints/space.md.
/// </summary>
public sealed class StarSystem : IDisposable
{
    /// <summary>Physics sub-steps per tick.</summary>
    public const int SubSteps = 4;

    /// <summary>How high above the surface a ship can land from (m).</summary>
    public const float LandingAltitude = 10_000f;

    private readonly SpacePhysics _physics = new();
    private readonly List<Rock> _rocks = new();
    private readonly List<Rock> _dynamicRocks = new();

    public StarSystem(int seed)
    {
        Seed = seed;
        _physics.AddStaticSphere(PlanetCenter, PlanetRadius);
        foreach (RockSpec spec in SystemGenerator.Rocks(seed))
        {
            int body = _physics.AddHull(spec.Position, spec.Rotation, spec.Points, 30f, spec.Dynamic, spec.Velocity, spec.Spin);
            if (body < 0)
            {
                continue;
            }
            var rock = new Rock
            {
                Body = body,
                Index = _rocks.Count,
                Points = spec.Points,
                Dynamic = spec.Dynamic,
                Position = spec.Position,
                Rotation = spec.Rotation,
                PreviousPosition = spec.Position,
                PreviousRotation = spec.Rotation,
                Velocity = spec.Velocity,
                Spin = spec.Spin
            };
            _rocks.Add(rock);
            if (rock.Dynamic)
            {
                _dynamicRocks.Add(rock);
            }
        }
    }

    /// <summary>The seed the system's contents come from.</summary>
    public int Seed { get; }

    public SpacePos StarPosition => SystemGenerator.StarPosition;
    public SpacePos PlanetCenter => SystemGenerator.PlanetCenter;
    public float PlanetRadius => SystemGenerator.PlanetRadius;
    public IReadOnlyList<Rock> Rocks => _rocks;

    /// <summary>The player's ship while it is in this system; null otherwise.</summary>
    public Ship? Ship { get; private set; }

    /// <summary>The pilot's input, set before each step.</summary>
    public ShipIntent Intent;

    /// <summary>Ticks stepped since the system was made or loaded.</summary>
    public long Ticks { get; private set; }

    /// <summary>The ship's height above the planet's surface (m); NaN without a ship.</summary>
    public double Altitude => Ship is Ship ship ? SpacePos.Distance(ship.Position, PlanetCenter) - PlanetRadius : double.NaN;

    /// <summary>Whether the ship can land: within <see cref="LandingAltitude"/> of the surface, at any speed.</summary>
    public bool InLandingZone => Ship is not null && Altitude <= LandingAltitude;

    /// <summary>Puts a ship at the launch point, level and at rest with the throttle at zero.</summary>
    public Ship PlaceShipAtLaunch(ShipDef def)
    {
        return PlaceShip(def, SystemGenerator.LaunchPoint, SystemGenerator.LaunchRotation, Vector3.Zero, Vector3.Zero, 0f);
    }

    /// <summary>
    /// Setup the normal game never performs (tests, scenarios): puts the ship at a pose with a
    /// velocity, keeping its throttle, without flying there.
    /// </summary>
    public void MoveShip(SpacePos position, Quaternion rotation, Vector3 velocity)
    {
        if (Ship is not Ship ship)
        {
            throw new InvalidOperationException("No ship in this system to move.");
        }
        PlaceShip(ship.Def, position, rotation, velocity, Vector3.Zero, ship.Throttle);
    }

    /// <summary>Takes the ship out of the system (it landed).</summary>
    public void RemoveShip()
    {
        if (Ship is Ship ship)
        {
            _physics.Remove(ship.Body);
            Ship = null;
        }
    }

    /// <summary>Advances the system one tick: flies the ship, steps the physics, and reads back every moving body.</summary>
    public void Step(float dt)
    {
        if (Ship is Ship ship)
        {
            Fly(ship, dt);
        }
        _physics.Step(dt, SubSteps);
        if (Ship is Ship flown)
        {
            ReadBack(flown);
        }
        foreach (Rock rock in _dynamicRocks)
        {
            rock.PreviousPosition = rock.Position;
            rock.PreviousRotation = rock.Rotation;
            (rock.Position, rock.Rotation) = _physics.GetPose(rock.Body);
            rock.Velocity = _physics.GetVelocity(rock.Body);
            rock.Spin = _physics.GetSpin(rock.Body);
        }
        Ticks++;
    }

    /// <summary>
    /// Flight assist: the throttle is a forward speed the ship thrusts or brakes to hold; strafing asks
    /// for a sideways and vertical speed and settles back to zero when released; turning asks for a
    /// turn rate and stops when released. Each axis thrusts toward its asked speed, up to its limit.
    /// </summary>
    private void Fly(Ship ship, float dt)
    {
        ShipDef def = ship.Def;
        if (Intent.ThrottleZero)
        {
            ship.Throttle = 0f;
        }
        float sweep = def.TopSpeed / def.ThrottleSweepSeconds;
        ship.Throttle = Mathf.Clamp(ship.Throttle + Mathf.Clamp(Intent.ThrottleChange, -1f, 1f) * sweep * dt, 0f, def.TopSpeed);

        Quaternion q = ship.Rotation;
        // Assist carries the velocity round with the nose: whatever the ship turned last tick, its
        // motion turns too, so a turn keeps the speed and the path follows the nose. The thrust
        // below only has the throttle, strafing, and bumps to answer.
        Quaternion turned = (q * ship.PreviousRotation.Inverse()).Normalized();
        ship.Velocity = turned * ship.Velocity;
        _physics.SetVelocity(ship.Body, ship.Velocity);
        Vector3 local = q.Inverse() * ship.Velocity;
        Vector3 target = new(
            Mathf.Clamp(Intent.Strafe.X, -1f, 1f) * def.StrafeSpeed,
            Mathf.Clamp(Intent.Strafe.Y, -1f, 1f) * def.StrafeSpeed,
            -ship.Throttle);
        Vector3 limits = new(def.SideAccel, def.SideAccel, def.ForwardAccel);
        Vector3 accel = Vector3.Zero;
        for (int axis = 0; axis < 3; axis++)
        {
            accel[axis] = Mathf.Clamp((target[axis] - local[axis]) / dt, -limits[axis], limits[axis]);
        }
        float mass = _physics.GetMass(ship.Body);
        _physics.ApplyForce(ship.Body, q * accel * mass);

        Vector3 localSpin = q.Inverse() * ship.Spin;
        Vector3 rates = new(def.TurnRate, def.TurnRate, def.RollRate);
        Vector3 angularAccel = Vector3.Zero;
        for (int axis = 0; axis < 3; axis++)
        {
            float asked = Mathf.Clamp(Intent.Turn[axis], -1f, 1f) * rates[axis];
            // Reach the asked rate over a few ticks, not one, so turns ease in and out.
            angularAccel[axis] = Mathf.Clamp((asked - localSpin[axis]) / (dt * 4f), -def.AngularAccel, def.AngularAccel);
        }
        // Torque = inertia x angular acceleration, with the hull box's inertia about each local axis.
        Vector3 e = def.HalfExtents * 2f;
        Vector3 inertia = new(
            mass / 12f * (e.Y * e.Y + e.Z * e.Z),
            mass / 12f * (e.X * e.X + e.Z * e.Z),
            mass / 12f * (e.X * e.X + e.Y * e.Y));
        _physics.ApplyTorque(ship.Body, q * (angularAccel * inertia));
    }

    private void ReadBack(Ship ship)
    {
        ship.PreviousPosition = ship.Position;
        ship.PreviousRotation = ship.Rotation;
        (ship.Position, ship.Rotation) = _physics.GetPose(ship.Body);
        Vector3 velocity = _physics.GetVelocity(ship.Body);
        velocity = KeepAboveSurface(ship, velocity);
        if (velocity.Length() > ship.Def.TopSpeed)
        {
            // A bump or a strafe on top of full throttle never carries the ship past its top speed.
            velocity = velocity.Normalized() * ship.Def.TopSpeed;
            _physics.SetVelocity(ship.Body, velocity);
        }
        ship.Velocity = velocity;
        ship.Spin = _physics.GetSpin(ship.Body);
    }

    /// <summary>
    /// The surface is solid. At top speed the ship moves 17 m a tick, and the physics' continuous
    /// collision does not stop it against a sphere this size, so the hull is held above the surface
    /// here: when any corner of the hull box is below it, the ship moves straight out until none is,
    /// and the part of its velocity into the planet is removed (no bounce). Returns the velocity.
    /// </summary>
    private Vector3 KeepAboveSurface(Ship ship, Vector3 velocity)
    {
        double distance = SpacePos.Distance(ship.Position, PlanetCenter);
        Vector3 up = (ship.Position - PlanetCenter).Normalized();
        Vector3 h = ship.Def.HalfExtents;
        float reach = 0f;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 local = new((corner & 1) == 0 ? -h.X : h.X, (corner & 2) == 0 ? -h.Y : h.Y, (corner & 4) == 0 ? -h.Z : h.Z);
            reach = Mathf.Max(reach, (ship.Rotation * local).Dot(-up));
        }
        double floor = PlanetRadius + reach;
        if (distance >= floor)
        {
            return velocity;
        }
        double scale = floor / distance;
        SpacePos c = PlanetCenter;
        SpacePos p = ship.Position;
        ship.Position = new SpacePos(c.X + (p.X - c.X) * scale, c.Y + (p.Y - c.Y) * scale, c.Z + (p.Z - c.Z) * scale);
        float inward = velocity.Dot(up);
        if (inward < 0f)
        {
            velocity -= up * inward;
        }
        _physics.SetPose(ship.Body, ship.Position, ship.Rotation);
        _physics.SetVelocity(ship.Body, velocity);
        return velocity;
    }

    private Ship PlaceShip(ShipDef def, SpacePos position, Quaternion rotation, Vector3 velocity, Vector3 spin, float throttle)
    {
        RemoveShip();
        int body = _physics.AddDynamicBox(position, rotation, def.HalfExtents, def.Density, bullet: true);
        _physics.SetVelocity(body, velocity);
        _physics.SetSpin(body, spin);
        Ship = new Ship
        {
            Body = body,
            Def = def,
            Position = position,
            Rotation = rotation,
            PreviousPosition = position,
            PreviousRotation = rotation,
            Velocity = velocity,
            Spin = spin,
            Throttle = throttle
        };
        return Ship;
    }

    // ---- Saving ------------------------------------------------------------

    /// <summary>The system's state: its seed, the ship if in space, and every dynamic rock.</summary>
    public SpaceSaveData Save()
    {
        var data = new SpaceSaveData
        {
            Seed = Seed
        };
        if (Ship is Ship ship)
        {
            data.Ship = new ShipSaveData
            {
                Type = ship.Def.Name,
                Throttle = ship.Throttle
            };
            Fill(data.Ship, 0, ship.Position, ship.Rotation, ship.Velocity, ship.Spin);
        }
        foreach (Rock rock in _dynamicRocks)
        {
            var body = new BodySaveData();
            Fill(body, rock.Index, rock.Position, rock.Rotation, rock.Velocity, rock.Spin);
            data.Rocks.Add(body);
        }
        return data;
    }

    /// <summary>A system from a save: regenerated from its seed, then given the saved poses and motion.</summary>
    public static StarSystem FromSave(SpaceSaveData data)
    {
        var system = new StarSystem(data.Seed);
        foreach (BodySaveData saved in data.Rocks)
        {
            if (saved.Index < 0 || saved.Index >= system._rocks.Count || !system._rocks[saved.Index].Dynamic)
            {
                continue;
            }
            Rock rock = system._rocks[saved.Index];
            (SpacePos position, Quaternion rotation, Vector3 velocity, Vector3 spin) = Read(saved);
            system._physics.SetPose(rock.Body, position, rotation);
            system._physics.SetVelocity(rock.Body, velocity);
            system._physics.SetSpin(rock.Body, spin);
            rock.Position = rock.PreviousPosition = position;
            rock.Rotation = rock.PreviousRotation = rotation;
            rock.Velocity = velocity;
            rock.Spin = spin;
        }
        if (data.Ship is ShipSaveData ship)
        {
            (SpacePos position, Quaternion rotation, Vector3 velocity, Vector3 spin) = Read(ship);
            system.PlaceShip(ShipDef.Scout, position, rotation, velocity, spin, Mathf.Clamp(ship.Throttle, 0f, ShipDef.Scout.TopSpeed));
        }
        return system;
    }

    private static void Fill(BodySaveData body, int index, SpacePos position, Quaternion rotation, Vector3 velocity, Vector3 spin)
    {
        body.Index = index;
        body.Position = new[] { position.X, position.Y, position.Z };
        body.Rotation = new[] { rotation.X, rotation.Y, rotation.Z, rotation.W };
        body.Velocity = new[] { velocity.X, velocity.Y, velocity.Z };
        body.Spin = new[] { spin.X, spin.Y, spin.Z };
    }

    private static (SpacePos, Quaternion, Vector3, Vector3) Read(BodySaveData body)
    {
        var position = new SpacePos(body.Position[0], body.Position[1], body.Position[2]);
        var rotation = new Quaternion(body.Rotation[0], body.Rotation[1], body.Rotation[2], body.Rotation[3]).Normalized();
        var velocity = new Vector3(body.Velocity[0], body.Velocity[1], body.Velocity[2]);
        var spin = new Vector3(body.Spin[0], body.Spin[1], body.Spin[2]);
        return (position, rotation, velocity, spin);
    }

    public void Dispose()
    {
        _physics.Dispose();
    }
}
