using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Saves;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>The cruise drive: when it engages, the charge, the fixed heading, the speed rule, locking, and dropping out.</summary>
public class CruiseDriveTests
{
    private const float Tick = 1f / 30f;

    private static StarSystem Launched(int seed, out Ship ship)
    {
        var system = new StarSystem(seed);
        ship = system.PlaceShipAtLaunch(ShipDef.Scout);
        return system;
    }

    private static void Step(StarSystem system, ShipIntent intent, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            system.Intent = intent;
            system.Step(Tick);
        }
    }

    private static void PressCruise(StarSystem system)
    {
        Step(system, new ShipIntent { Cruise = true }, 1);
    }

    /// <summary>A rotation whose nose (-z) points along a direction.</summary>
    private static Quaternion Facing(Vector3 direction)
    {
        Vector3 up = Mathf.Abs(direction.Dot(Vector3.Up)) > 0.99f ? Vector3.Back : Vector3.Up;
        return Basis.LookingAt(direction, up).GetRotationQuaternion();
    }

    /// <summary>Places the ship, at rest, nose toward a point, turned off it by some degrees.</summary>
    /// <remarks>Moving the ship makes a new <see cref="Ship"/>: re-read <see cref="StarSystem.Ship"/> after.</remarks>
    private static void Aim(StarSystem system, SpacePos from, SpacePos at, float offDegrees = 0f)
    {
        Vector3 direction = CruiseDrive.Direction(from, at);
        Vector3 side = direction.Cross(Mathf.Abs(direction.Dot(Vector3.Up)) > 0.99f ? Vector3.Back : Vector3.Up).Normalized();
        direction = direction.Rotated(side, Mathf.DegToRad(offDegrees));
        system.MoveShip(from, Facing(direction), Vector3.Zero);
    }

    /// <summary>Charges and engages the drive (3 s).</summary>
    private static void Engage(StarSystem system)
    {
        PressCruise(system);
        Step(system, new ShipIntent(), (int)(CruiseDrive.ChargeSeconds * 30) + 1);
        Assert.Equal(CruiseState.Cruising, system.Cruise.State);
    }

    /// <summary>Cruises until the drive drops out; returns the seconds it took (fails past the limit).</summary>
    private static float CruiseUntilOff(StarSystem system, float limit)
    {
        int ticks = 0;
        while (system.Cruise.State == CruiseState.Cruising)
        {
            Step(system, new ShipIntent(), 1);
            ticks++;
            Assert.True(ticks * Tick < limit, $"still cruising after {limit} s");
        }
        return ticks * Tick;
    }

    /// <summary>Whether the straight path from a point to a target's arrival sphere passes through no other arrival sphere.</summary>
    private static bool Clear(StarSystem system, SpacePos from, PointOfInterest target)
    {
        Vector3 d = CruiseDrive.Direction(from, target.Center);
        double length = SpacePos.Distance(from, target.Center);
        foreach (PointOfInterest point in system.Points)
        {
            if (point == target)
            {
                continue;
            }
            // Inside a sphere the path may cross it, but never the planet itself.
            double radius = SpacePos.Distance(from, point.Center) < point.ArrivalRadius
                ? point.Planet?.Radius + CruiseDrive.SurfaceClearance ?? 0
                : point.ArrivalRadius * 1.05;
            double ox = point.Center.X - from.X;
            double oy = point.Center.Y - from.Y;
            double oz = point.Center.Z - from.Z;
            double along = Math.Clamp(ox * d.X + oy * d.Y + oz * d.Z, 0, length);
            double cx = ox - d.X * along;
            double cy = oy - d.Y * along;
            double cz = oz - d.Z * along;
            if (Math.Sqrt(cx * cx + cy * cy + cz * cz) < radius)
            {
                return false;
            }
        }
        return true;
    }

    [Fact]
    public void TheDrive_WillNotEngage_InTheLandingZone_OrInsideAField()
    {
        using StarSystem system = Launched(3, out _);
        system.MoveShip(system.Home.Center + new Vector3(0f, system.Home.Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
        PressCruise(system);
        Assert.Equal(CruiseState.Off, system.Cruise.State);
        Assert.Equal("Home", system.CruiseBlocker?.Name);

        system.MoveShip(SystemGenerator.FieldCenter + new Vector3(0f, 0f, 10_000f), Quaternion.Identity, Vector3.Zero);
        PressCruise(system);
        Assert.Equal(CruiseState.Off, system.Cruise.State);
        Assert.Equal("Field A", system.CruiseBlocker?.Name);

        system.MoveShip(SystemGenerator.LaunchPoint, Quaternion.Identity, Vector3.Zero);
        Assert.Null(system.CruiseBlocker);
    }

    [Fact]
    public void TheDrive_ChargesForThreeSeconds_WhileTheShipFliesAsUsual_AndAPressCancelsIt()
    {
        using StarSystem system = Launched(3, out Ship ship);
        PressCruise(system);
        Assert.Equal(CruiseState.Charging, system.Cruise.State);
        Step(system, new ShipIntent { ThrottleChange = 1f }, 84);
        Assert.Equal(CruiseState.Charging, system.Cruise.State);
        Assert.True(ship.ForwardSpeed > 100f);

        PressCruise(system);
        Assert.Equal(CruiseState.Off, system.Cruise.State);

        PressCruise(system);
        Step(system, new ShipIntent(), 88);
        Assert.Equal(CruiseState.Charging, system.Cruise.State);
        Step(system, new ShipIntent(), 3);
        Assert.Equal(CruiseState.Cruising, system.Cruise.State);
    }

    [Fact]
    public void Cruising_IgnoresTurnsStrafesAndTheThrottle_AndKeepsItsHeading()
    {
        using StarSystem system = Launched(3, out Ship ship);
        // Straight up out of the system's plane: nothing ahead to lock or reach.
        Aim(system, SystemGenerator.LaunchPoint, SystemGenerator.LaunchPoint + new Vector3(0f, 1e6f, 0f));
        ship = system.Ship!;
        Engage(system);
        Assert.Null(system.Cruise.Locked);
        Quaternion rotation = ship.Rotation;
        float throttle = ship.Throttle;

        Step(system, new ShipIntent { Turn = new Vector3(1f, 1f, 1f), Strafe = new Vector2(1f, 1f), ThrottleChange = 1f }, 60);

        Assert.Equal(CruiseState.Cruising, system.Cruise.State);
        Assert.True(ship.Rotation.IsEqualApprox(rotation));
        Assert.Equal(throttle, ship.Throttle);
        Assert.True(ship.Velocity.Normalized().IsEqualApprox(Vector3.Up));
    }

    [Fact]
    public void TheSpeed_IsTheDistanceToTheNearestArrivalSphereOverSixSeconds_ForTheScout_WithinItsLimits()
    {
        using StarSystem system = Launched(3, out Ship ship);
        Aim(system, SystemGenerator.LaunchPoint, SystemGenerator.LaunchPoint + new Vector3(0f, 1e6f, 0f));
        ship = system.Ship!;
        Engage(system);

        for (int second = 0; second < 120; second++)
        {
            SpacePos before = ship.Position;
            Step(system, new ShipIntent(), 1);
            double nearest = system.Points
                .Where(p => SpacePos.Distance(before, p.Center) >= p.ArrivalRadius)
                .Min(p => SpacePos.Distance(before, p.Center) - p.ArrivalRadius);
            double expected = CruiseDrive.SpeedFor(nearest, ShipDef.Scout);
            Assert.Equal(expected, system.Cruise.Speed, expected * 1e-6);
            Assert.Equal(expected * Tick, SpacePos.Distance(before, ship.Position), expected * Tick * 1e-4);
            Step(system, new ShipIntent(), 29);
        }
        Assert.True(system.Cruise.Speed > 1e8, $"speed {system.Cruise.Speed:E2} after 2 minutes");
    }

    [Fact]
    public void ThreeDegreesOff_LocksTheTarget_AndFourDoesNot()
    {
        int seed = Enumerable.Range(1, 100).First(s => SystemGenerator.Layout(s).PlanetBodies.Count > 1);
        using StarSystem system = Launched(seed, out _);
        PointOfInterest target = system.Points.First(p => p.Planet is { Home: false });

        Aim(system, SystemGenerator.LaunchPoint, target.Center, 2.5f);
        Engage(system);
        Assert.Equal(target, system.Cruise.Locked);

        Aim(system, SystemGenerator.LaunchPoint, target.Center, 4f);
        Engage(system);
        Assert.Null(system.Cruise.Locked);
    }

    [Fact]
    public void ALockedTrip_ToEachPlanet_ArrivesAtItsArrivalSphere_WithTheNoseOnItsLimb_InUnderFiveMinutes()
    {
        int trips = 0;
        float longest = 0f;
        foreach (int seed in new[] { 2, 3, 5, 8 })
        {
            using StarSystem system = Launched(seed, out Ship ship);
            foreach (PointOfInterest target in system.Points.Where(p => p.Planet is { Home: false }))
            {
                if (!Clear(system, SystemGenerator.LaunchPoint, target))
                {
                    continue;
                }
                Aim(system, SystemGenerator.LaunchPoint, target.Center, 1f);
                ship = system.Ship!;
                Engage(system);
                Assert.Equal(target, system.Cruise.Locked);

                float seconds = CruiseUntilOff(system, 300f);

                Assert.Equal(target.ArrivalRadius, SpacePos.Distance(ship.Position, target.Center), 1.0);
                // The nose has pitched up onto the limb: the horizon across the view's middle, the
                // planet filling its lower half.
                float limb = (float)Math.Asin(target.Planet!.Radius / target.ArrivalRadius);
                Assert.Equal(limb, ship.Forward.AngleTo(CruiseDrive.Direction(ship.Position, target.Center)), 0.01f);
                Assert.True(ship.Forward.Dot(ship.Rotation * Vector3.Up) < 1e-4f);
                longest = Math.Max(longest, seconds);
                trips++;
            }
        }
        Assert.True(trips >= 5, $"only {trips} clear trips");
        Assert.True(longest > 60f, $"the longest trip took {longest} s");
    }

    [Fact]
    public void AStockScoutsTrip_TakesHalfAgainAsLong_AsOneWithThrustersTwo()
    {
        var upgrades = new ShipUpgrades();
        upgrades.Load(ShipUpgrade.Thrusters, 2);
        using StarSystem system = Launched(2, out _);
        PointOfInterest target = system.Points.First(p => p.Planet is { Home: false } && Clear(system, SystemGenerator.LaunchPoint, p));

        Aim(system, SystemGenerator.LaunchPoint, target.Center, 1f);
        Engage(system);
        float stock = CruiseUntilOff(system, 600f);

        system.Refit(ShipDef.Scout.With(upgrades));
        Aim(system, SystemGenerator.LaunchPoint, target.Center, 1f);
        Engage(system);
        float fitted = CruiseUntilOff(system, 600f);

        Assert.Equal(1.5f, stock / fitted, 0.05f);
    }

    [Fact]
    public void NearingALockedPlanet_TheNosePitchesUpSmoothly_OnlyOnceThePlanetIsLarge()
    {
        int seed = Enumerable.Range(1, 100).First(s =>
        {
            using var probe = new StarSystem(s);
            return probe.Points.Any(p => p.Planet is { Home: false } && Clear(probe, SystemGenerator.LaunchPoint, p));
        });
        using StarSystem system = Launched(seed, out _);
        PointOfInterest target = system.Points.First(p => p.Planet is { Home: false } && Clear(system, SystemGenerator.LaunchPoint, p));
        Aim(system, SystemGenerator.LaunchPoint, target.Center);
        Engage(system);
        float previous = 0f;
        float largestStep = 0f;
        while (system.Cruise.State == CruiseState.Cruising)
        {
            Ship ship = system.Ship!;
            float pitch = ship.Forward.AngleTo(system.Cruise.Heading);
            double angular = Math.Asin(target.Planet!.Radius / SpacePos.Distance(ship.Position, target.Center));
            if (angular < CruiseDrive.PitchFrom)
            {
                Assert.True(pitch < 0.001f, $"pitched {pitch} with the planet {angular} rad across");
            }
            largestStep = Math.Max(largestStep, pitch - previous);
            previous = pitch;
            Step(system, new ShipIntent(), 1);
        }
        Assert.True(previous > 0.5f, $"the nose ended {previous} rad up");
        Assert.True(largestStep < 0.05f, $"the nose jumped {largestStep} rad in a tick");
    }

    [Fact]
    public void APathThroughAnotherArrivalSphere_DropsOutThere()
    {
        int seed = Enumerable.Range(1, 100).First(s => SystemGenerator.Layout(s).PlanetBodies.Count > 1);
        using StarSystem system = Launched(seed, out Ship ship);
        PointOfInterest target = system.Points.First(p => p.Planet is { Home: false });
        PointOfInterest field = system.Points.Last(p => p.Kind == PointKind.Field);
        // Beyond the field from the target, so the field lies on the way.
        // Beyond the field, 15 km off the line through its center, so the target is nearer the nose
        // than the field (and locks) while the path still crosses the field's 25 km sphere.
        Vector3 away = CruiseDrive.Direction(target.Center, field.Center);
        Vector3 side = away.Cross(Vector3.Up).Normalized();
        SpacePos start = field.Center + away * 2_000_000f + side * 15_000f;
        Aim(system, start, target.Center);
        ship = system.Ship!;
        Engage(system);
        Assert.Equal(target, system.Cruise.Locked);

        CruiseUntilOff(system, 300f);

        Assert.Equal(field.ArrivalRadius, SpacePos.Distance(ship.Position, field.Center), 1.0);
    }

    [Fact]
    public void DroppingOut_ReturnsTheShipToThePhysics_AtTheThrottlesSpeed()
    {
        using StarSystem system = Launched(3, out Ship ship);
        Aim(system, SystemGenerator.LaunchPoint, SystemGenerator.LaunchPoint + new Vector3(0f, 1e6f, 0f));
        ship = system.Ship!;
        Step(system, new ShipIntent { ThrottleChange = 1f }, 36);
        float throttle = ship.Throttle;
        Engage(system);
        Step(system, new ShipIntent(), 300);
        SpacePos far = ship.Position;

        PressCruise(system);
        Step(system, new ShipIntent(), 3);

        Assert.Equal(CruiseState.Off, system.Cruise.State);
        Assert.Equal(throttle, ship.ForwardSpeed, 1f);
        Assert.Equal(throttle, ship.Velocity.Length(), 1f);
        Assert.True(SpacePos.Distance(far, ship.Position) < 1_000);
    }

    [Fact]
    public void ASaveMidCruise_LoadsMidCruise_AndFinishesTheSameTrip()
    {
        int seed = Enumerable.Range(1, 100).First(s =>
        {
            using var probe = new StarSystem(s);
            return probe.Points.Any(p => p.Planet is { Home: false } && Clear(probe, SystemGenerator.LaunchPoint, p));
        });
        using Session session = Session.NewInSpace(seed);
        StarSystem system = session.System;
        PointOfInterest target = system.Points.First(p => p.Planet is { Home: false } && Clear(system, SystemGenerator.LaunchPoint, p));
        Aim(system, SystemGenerator.LaunchPoint, target.Center);
        Engage(system);
        Step(system, new ShipIntent(), 900);

        var file = new SaveFile
        {
            Sim = session.Planet.Save(),
            Session = session.Save(),
            Header = new SaveHeader
            {
                SaveVersion = SaveFormat.Version
            }
        };
        SaveFile read = SaveFormat.Read(SaveFormat.Write(file));
        using Session loaded = Session.FromSave(read.Sim, read.Session);
        StarSystem again = loaded.System;

        Assert.Equal(CruiseState.Cruising, again.Cruise.State);
        Assert.Equal(target.Index, again.Cruise.Locked?.Index);
        float first = CruiseUntilOff(system, 300f);
        float second = CruiseUntilOff(again, 300f);
        Assert.Equal(first, second, 0.1f);
        Assert.True(SpacePos.Distance(system.Ship!.Position, again.Ship!.Position) < 10);
    }
}
