using System;
using System.Collections.Generic;
using Godot;

namespace Telaelus.Sim.Space;

/// <summary>
/// One solar system's simulation: a physics world with the system's planets and rocks, and the
/// player's ship while it is in space. It flies the ship from <see cref="Intent"/> with flight
/// assist always on, or with the cruise drive (<see cref="Cruise"/>). Its contents come from a
/// seed (<see cref="SystemGenerator"/>). See docs/blueprints/space.md.
/// </summary>
public sealed partial class StarSystem : IDisposable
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
        Layout = SystemGenerator.Layout(seed);
        foreach (PlanetBody planet in Layout.PlanetBodies)
        {
            _planetBodies.Add(_physics.AddStaticSphere(planet.Center, planet.Radius));
        }
        // Field A's rocks first, so a rock's index stays what it was before the other fields existed.
        foreach (AsteroidField field in Layout.Fields)
        {
            AddRocks(field);
        }
        _points = new List<PointOfInterest>(Layout.Points);
        AddPatrols();
    }

    private void AddRocks(AsteroidField field)
    {
        foreach (RockSpec spec in SystemGenerator.Rocks(Seed, field))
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
                Field = field.Index,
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
            _rocksByBody[body] = rock;
            if (rock.Dynamic)
            {
                _dynamicRocks.Add(rock);
            }
        }
    }

    /// <summary>The seed the system's contents come from.</summary>
    public int Seed { get; }

    /// <summary>The planets, fields, and points of interest.</summary>
    public SystemLayout Layout { get; }

    public SpacePos StarPosition => SystemGenerator.StarPosition;
    public IReadOnlyList<PlanetBody> PlanetBodies => Layout.PlanetBodies;
    /// <summary>Every point of interest: the layout's (the star, planets, fields), then each station in the order deployed.</summary>
    public IReadOnlyList<PointOfInterest> Points => _points;

    /// <summary>The starter planet, the only one a ship lands on for now.</summary>
    public PlanetBody Home => Layout.PlanetBodies[0];
    public IReadOnlyList<Rock> Rocks => _rocks;

    /// <summary>The cruise drive's state.</summary>
    public CruiseDrive Cruise { get; } = new();

    /// <summary>The player's ship while it is in this system; null otherwise.</summary>
    public Ship? Ship { get; private set; }

    /// <summary>The pilot's input, set before each step.</summary>
    public ShipIntent Intent;

    /// <summary>Ticks stepped since the system was made or loaded.</summary>
    public long Ticks { get; private set; }

    /// <summary>The planet whose surface is nearest the ship (Home without a ship).</summary>
    public PlanetBody NearestPlanet => Ship is Ship ship ? NearestPlanetTo(ship.Position) : Home;

    /// <summary>The ship's height above the nearest planet's surface (m); NaN without a ship.</summary>
    public double Altitude => Ship is Ship ship ? AltitudeOver(NearestPlanet, ship.Position) : double.NaN;

    /// <summary>
    /// The planet whose landing zone the ship is in: the nearest planet, when it is landable and
    /// the ship is within <see cref="LandingAltitude"/> of its surface, at any speed, and not
    /// cruising; null otherwise.
    /// </summary>
    public PlanetBody? LandingPlanet => Ship is not null && Cruise.State != CruiseState.Cruising
        && NearestPlanet is { Landable: true } planet && Altitude <= LandingAltitude ? planet : null;

    /// <summary>Whether the ship is in a landable planet's landing zone (<see cref="LandingPlanet"/>).</summary>
    public bool InLandingZone => LandingPlanet is not null;

    /// <summary>
    /// What stops the cruise drive engaging here: the planet whose surface is within
    /// <see cref="LandingAltitude"/>, or the field whose arrival sphere the ship is in; null when
    /// nothing does (or there is no ship).
    /// </summary>
    public PointOfInterest? CruiseBlocker
    {
        get
        {
            if (Ship is not Ship ship)
            {
                return null;
            }
            foreach (PointOfInterest point in Points)
            {
                bool blocks = point.Kind switch
                {
                    PointKind.Planet => AltitudeOver(point.Planet!, ship.Position) <= LandingAltitude,
                    PointKind.Field => SpacePos.Distance(ship.Position, point.Center) < point.ArrivalRadius,
                    _ => false
                };
                if (blocks)
                {
                    return point;
                }
            }
            return null;
        }
    }

    public static double AltitudeOver(PlanetBody planet, SpacePos at) => SpacePos.Distance(at, planet.Center) - planet.Radius;

    private PlanetBody NearestPlanetTo(SpacePos at)
    {
        PlanetBody nearest = Home;
        double best = double.MaxValue;
        foreach (PlanetBody planet in PlanetBodies)
        {
            double altitude = AltitudeOver(planet, at);
            if (altitude < best)
            {
                best = altitude;
                nearest = planet;
            }
        }
        return nearest;
    }

    /// <summary>The point of interest for a planet or field name ("III", "Field B", "Star").</summary>
    public PointOfInterest? Point(string name)
    {
        foreach (PointOfInterest point in Points)
        {
            if (string.Equals(point.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return point;
            }
        }
        return null;
    }

    /// <summary>Puts a ship at a planet's launch point (Home's by default), level and at rest with the throttle at zero.</summary>
    public Ship PlaceShipAtLaunch(ShipDef def, PlanetBody? over = null)
    {
        SpacePos at = over is PlanetBody planet ? SystemGenerator.LaunchPointOver(planet) : SystemGenerator.LaunchPoint;
        return PlaceShip(def, at, SystemGenerator.LaunchRotation, Vector3.Zero, Vector3.Zero, 0f);
    }

    /// <summary>
    /// Setup the normal game never performs (tests, scenarios): puts the ship at a pose with a
    /// velocity, keeping its throttle unless given one, without flying there.
    /// </summary>
    public void MoveShip(SpacePos position, Quaternion rotation, Vector3 velocity, float? throttle = null)
    {
        if (Ship is not Ship ship)
        {
            throw new InvalidOperationException("No ship in this system to move.");
        }
        PlaceShip(ship.Def, position, rotation, velocity, Vector3.Zero, Mathf.Clamp(throttle ?? ship.Throttle, 0f, ship.Def.TopSpeed));
    }

    /// <summary>Setup (scenarios, admin commands): puts the ship at an offset (m) from a point's center, at rest with its nose toward the point, keeping its throttle.</summary>
    public void MoveShipNear(PointOfInterest point, Vector3 offset)
    {
        Vector3 direction = offset.LengthSquared() > 0f ? -offset.Normalized() : Vector3.Forward;
        MoveShip(point.Center + offset, Facing(direction), Vector3.Zero);
    }

    /// <summary>Setup (scenarios, admin commands): turns the ship's nose to a point, at rest where it is, keeping its throttle.</summary>
    public void FaceShip(PointOfInterest point)
    {
        if (Ship is not Ship ship)
        {
            throw new InvalidOperationException("No ship in this system to turn.");
        }
        MoveShip(ship.Position, Facing(CruiseDrive.Direction(ship.Position, point.Center)), Vector3.Zero);
    }

    /// <summary>A rotation with the nose along a direction, level where it can be.</summary>
    private static Quaternion Facing(Vector3 direction)
    {
        Vector3 up = Mathf.Abs(direction.Dot(Vector3.Up)) > 0.99f ? Vector3.Back : Vector3.Up;
        return CruiseDrive.LookRotation(direction, up);
    }

    /// <summary>The awake AI ship nearest the player's ship, or null with none awake or no ship.</summary>
    public AiShip? NearestAwakeAiShip()
    {
        if (Ship is not Ship own)
        {
            return null;
        }
        AiShip? nearest = null;
        double best = double.MaxValue;
        foreach (AiShip ai in AiShips)
        {
            if (ai.Ship is Ship body && SpacePos.Distance(body.Position, own.Position) is double distance && distance < best)
            {
                best = distance;
                nearest = ai;
            }
        }
        return nearest;
    }

    /// <summary>Takes the ship out of the system (it landed); every patrol goes back on rails.</summary>
    public void RemoveShip()
    {
        RemoveShipBody();
        SleepAll();
        _bolts.Clear();
    }

    /// <summary>Takes the ship's body out, cruise and dock reset, leaving the patrols as they are (the ship is placed again at once).</summary>
    private void RemoveShipBody()
    {
        Cruise.Stop();
        EndDock();
        if (Ship is Ship ship)
        {
            _physics.Remove(ship.Body);
            Ship = null;
        }
    }

    /// <summary>
    /// Advances the system one tick: flies or cruises the ship, wakes, sleeps, and flies the AI
    /// ships, steps the physics, and reads back every moving body.
    /// </summary>
    public void Step(float dt)
    {
        if (Ship is Ship ship)
        {
            if (Dock != DockState.None)
            {
                StepDock(ship, dt);
                _physics.Step(dt, SubSteps);
                StepRocks();
                StepBolts(dt);
                ExpirePods();
                Ticks++;
                Time += dt;
                return;
            }
            if (Intent.Cruise)
            {
                PressCruise(ship);
            }
            if (Cruise.State == CruiseState.Charging && Cruise.Charge(dt))
            {
                if (CruiseBlocker is null)
                {
                    Cruise.Begin(ship, Points);
                    _physics.SetVelocity(ship.Body, Vector3.Zero);
                    _physics.SetSpin(ship.Body, Vector3.Zero);
                }
                else
                {
                    Cruise.Stop();
                }
            }
            if (Cruise.State == CruiseState.Cruising)
            {
                // Out of the physics: the drive moves the ship, which collides with nothing.
                bool arrived = Cruise.Step(ship, Points, dt);
                _physics.SetPose(ship.Body, ship.Position, ship.Rotation);
                Burn(ship.Def.CruiseFuelPerSecond * dt);
                // An empty tank drops the ship out where it is.
                if (arrived || TankEmpty)
                {
                    DropOut(ship);
                }
            }
            else
            {
                FirePlayer(ship);
                Fly(ship, Intent, dt);
            }
        }
        StepPatrols(dt);
        _physics.Step(dt, SubSteps);
        if (Ship is Ship flown && Cruise.State != CruiseState.Cruising)
        {
            ReadBack(flown);
            ApplyHits(flown);
        }
        AfterPatrols();
        StepRocks();
        StepBolts(dt);
        ExpirePods();
        Ticks++;
        Time += dt;
    }

    private void StepRocks()
    {
        foreach (Rock rock in _dynamicRocks)
        {
            rock.PreviousPosition = rock.Position;
            rock.PreviousRotation = rock.Rotation;
            (rock.Position, rock.Rotation) = _physics.GetPose(rock.Body);
            rock.Velocity = _physics.GetVelocity(rock.Body);
            rock.Spin = _physics.GetSpin(rock.Body);
        }
    }

    /// <summary>C: engages the cruise drive (when nothing blocks it), cancels its charge, or turns it off.</summary>
    private void PressCruise(Ship ship)
    {
        switch (Cruise.State)
        {
            case CruiseState.Off:
                if (CruiseBlocker is null && !TankEmpty)
                {
                    Cruise.StartCharge();
                }
                break;
            case CruiseState.Charging:
                Cruise.Stop();
                break;
            case CruiseState.Cruising:
                DropOut(ship);
                break;
        }
    }

    /// <summary>Ends a cruise: the ship returns to the physics at the throttle's speed along its nose, with no spin.</summary>
    private void DropOut(Ship ship)
    {
        Cruise.Stop();
        ship.Velocity = ship.Forward * ship.Throttle;
        ship.Spin = Vector3.Zero;
        _physics.SetPose(ship.Body, ship.Position, ship.Rotation);
        _physics.SetVelocity(ship.Body, ship.Velocity);
        _physics.SetSpin(ship.Body, Vector3.Zero);
    }

    /// <summary>The fastest the throttle goes: the top speed, or <see cref="ShipDef.EmptyThrust"/> of it with the tank empty.</summary>
    public float ThrottleLimit => Ship is Ship ship ? LimitOf(ship) : 0f;

    /// <summary>A ship's throttle limit: only the player's ship has a tank to run empty.</summary>
    private float LimitOf(Ship ship) => ship.Def.TopSpeed * (ship == Ship && TankEmpty ? ship.Def.EmptyThrust : 1f);

    /// <summary>
    /// Flight assist: the throttle is a forward speed the ship thrusts or brakes to hold; strafing asks
    /// for a sideways and vertical speed and settles back to zero when released; turning asks for a
    /// turn rate and stops when released. Each axis thrusts toward its asked speed, up to its limit.
    /// The player's thrust burns fuel; with the tank empty the throttle and every thrust are cut to
    /// <see cref="ShipDef.EmptyThrust"/> and burn nothing, and turning is unchanged. AI ships fly by
    /// the same rules from their pilots' intents and burn nothing. Pitch and yaw are clamped together
    /// to a length of 1, so no direction turns faster than the turn rate.
    /// </summary>
    private void Fly(Ship ship, ShipIntent intent, float dt)
    {
        ShipDef def = ship.Def;
        bool player = ship == Ship;
        if (intent.ThrottleZero)
        {
            ship.Throttle = 0f;
        }
        float sweep = def.TopSpeed / def.ThrottleSweepSeconds;
        ship.Throttle = Mathf.Clamp(ship.Throttle + Mathf.Clamp(intent.ThrottleChange, -1f, 1f) * sweep * dt, 0f, LimitOf(ship));
        if (intent.MatchSpeed is float match && intent.ThrottleChange == 0f && !intent.ThrottleZero)
        {
            ship.Throttle = Mathf.MoveToward(ship.Throttle, Mathf.Clamp(match, 0f, LimitOf(ship)), sweep * dt);
        }
        float thrust = player && TankEmpty ? def.EmptyThrust : 1f;

        Quaternion q = ship.Rotation;
        // Assist carries the velocity round with the nose: whatever the ship turned last tick, its
        // motion turns too, so a turn keeps the speed and the path follows the nose. The thrust
        // below only has the throttle, strafing, and bumps to answer.
        Quaternion turned = (q * ship.PreviousRotation.Inverse()).Normalized();
        ship.Velocity = turned * ship.Velocity;
        _physics.SetVelocity(ship.Body, ship.Velocity);
        Vector3 local = q.Inverse() * ship.Velocity;
        Vector3 target = new(
            Mathf.Clamp(intent.Strafe.X, -1f, 1f) * def.StrafeSpeed,
            Mathf.Clamp(intent.Strafe.Y, -1f, 1f) * def.StrafeSpeed,
            -ship.Throttle);
        Vector3 limits = new Vector3(def.SideAccel, def.SideAccel, def.ForwardAccel) * thrust;
        Vector3 accel = Vector3.Zero;
        for (int axis = 0; axis < 3; axis++)
        {
            accel[axis] = Mathf.Clamp((target[axis] - local[axis]) / dt, -limits[axis], limits[axis]);
        }
        float mass = _physics.GetMass(ship.Body);
        _physics.ApplyForce(ship.Body, q * accel * mass);
        if (player)
        {
            BurnThrust(def, accel, dt);
        }

        Vector3 localSpin = q.Inverse() * ship.Spin;
        Vector3 rates = new(def.TurnRate, def.TurnRate, def.RollRate);
        Vector2 pitchYaw = new Vector2(intent.Turn.X, intent.Turn.Y).LimitLength(1f);
        Vector3 turn = new(pitchYaw.X, pitchYaw.Y, Mathf.Clamp(intent.Turn.Z, -1f, 1f));
        Vector3 angularAccel = Vector3.Zero;
        for (int axis = 0; axis < 3; axis++)
        {
            float asked = turn[axis] * rates[axis];
            // Reach the asked rate over a few ticks, not one, so turns ease in and out.
            angularAccel[axis] = Mathf.Clamp((asked - localSpin[axis]) / (dt * 4f), -def.AngularAccel, def.AngularAccel);
        }
        // Pitch and yaw share one limit, so a diagonal turn spins up no faster than a straight one.
        Vector2 pitchYawAccel = new Vector2(angularAccel.X, angularAccel.Y).LimitLength(def.AngularAccel);
        angularAccel = new Vector3(pitchYawAccel.X, pitchYawAccel.Y, angularAccel.Z);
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
        PlanetBody planet = NearestPlanetTo(ship.Position);
        SpacePos center = planet.Center;
        double distance = SpacePos.Distance(ship.Position, center);
        Vector3 up = CruiseDrive.Direction(center, ship.Position);
        Vector3 h = ship.Def.HalfExtents;
        float reach = 0f;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 local = new((corner & 1) == 0 ? -h.X : h.X, (corner & 2) == 0 ? -h.Y : h.Y, (corner & 4) == 0 ? -h.Z : h.Z);
            reach = Mathf.Max(reach, (ship.Rotation * local).Dot(-up));
        }
        double floor = planet.Radius + reach;
        if (distance >= floor)
        {
            return velocity;
        }
        double scale = floor / distance;
        SpacePos c = center;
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

    /// <summary>Gives the ship in space new numbers (an upgrade was fitted); the throttle stays within its top speed.</summary>
    public void Refit(ShipDef def)
    {
        if (Ship is Ship ship)
        {
            ship.Def = def;
            ship.Throttle = Mathf.Clamp(ship.Throttle, 0f, def.TopSpeed);
        }
    }

    private Ship PlaceShip(ShipDef def, SpacePos position, Quaternion rotation, Vector3 velocity, Vector3 spin, float throttle)
    {
        RemoveShipBody();
        int body = _physics.AddDynamicBox(position, rotation, def.HalfExtents, def.Density, bullet: true, hitEvents: true);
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
            Seed = Seed,
            Fuel = Fuel,
            Hull = Hull
        };
        if (Ship is Ship ship)
        {
            data.Ship = new ShipSaveData
            {
                Type = ship.Def.Name,
                Throttle = ship.Throttle
            };
            // Cruising, the ship is out of the physics: its velocity is the drive's, not saved as motion.
            Vector3 velocity = Cruise.State == CruiseState.Cruising ? Vector3.Zero : ship.Velocity;
            Fill(data.Ship, 0, ship.Position, ship.Rotation, velocity, ship.Spin);
            data.Cruise = Cruise.Save();
            data.DockedAt = DockedAt?.Planet;
        }
        data.Stations = SaveStations();
        data.Pods = SavePods();
        data.Clock = Time;
        data.Patrols = SavePatrols();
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
        var system = new StarSystem(data.Seed)
        {
            Time = data.Clock ?? 0.0
        };
        system.SetCondition(data.Fuel ?? ShipDef.Scout.FuelCapacity, data.Hull ?? ShipDef.Scout.Hull);
        system.LoadStations(data.Stations);
        system.LoadPods(data.Pods);
        system.LoadPatrols(data.Patrols);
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
            if (data.Cruise is CruiseSaveData cruise)
            {
                system.Cruise.Load(cruise, system.Points);
            }
            if (data.DockedAt is int docked && system.StationOf(docked) is Station station)
            {
                system.SetDocked(station);
            }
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
