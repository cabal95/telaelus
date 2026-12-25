using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>The home system's flight model and physics: throttle, strafe, turns, top speed, collisions, precision.</summary>
public class SpaceFlightTests
{
    private const float Tick = 1f / 30f;

    private static StarSystem Launched(out Ship ship)
    {
        var system = new StarSystem(7);
        ship = system.PlaceShipAtLaunch(ShipDef.Scout);
        return system;
    }

    private static void Fly(StarSystem system, ShipIntent intent, float seconds, Action? eachTick = null)
    {
        system.Intent = intent;
        for (int i = 0; i < (int)MathF.Round(seconds / Tick); i++)
        {
            system.Step(Tick);
            eachTick?.Invoke();
        }
    }

    private static Vector3 LocalVelocity(Ship ship) => ship.Rotation.Inverse() * ship.Velocity;

    [Fact]
    public void Launch_PutsTheShipAtTheLaunchPoint_AtRest_AboveTheLandingZone()
    {
        using StarSystem system = Launched(out Ship ship);

        Assert.Equal(system.LaunchPoint(), ship.Position);
        Assert.Equal(0f, ship.Throttle);
        Assert.Equal(Vector3.Zero, ship.Velocity);
        Assert.Equal(SystemGenerator.LaunchAltitude, system.Altitude, 0.01);
        Assert.False(system.InLandingZone);
    }

    [Fact]
    public void Throttle_HoldsItsSpeed_AfterTheControlIsReleased()
    {
        using StarSystem system = Launched(out Ship ship);

        // Half the sweep time takes the throttle to half the top speed.
        Fly(system, new ShipIntent { ThrottleChange = 1f }, ShipDef.Scout.ThrottleSweepSeconds / 2f);
        Assert.Equal(125f, ship.Throttle, 1f);

        Fly(system, new ShipIntent(), 10f);
        Assert.Equal(125f, ship.Throttle, 1f);
        Assert.Equal(125f, ship.ForwardSpeed, 1f);

        // Throttle down held past zero stops at zero (no reverse).
        Fly(system, new ShipIntent { ThrottleChange = -1f }, ShipDef.Scout.ThrottleSweepSeconds);
        Assert.Equal(0f, ship.Throttle);
        Fly(system, new ShipIntent(), 10f);
        Assert.Equal(0f, ship.ForwardSpeed, 0.5f);
    }

    [Fact]
    public void Strafe_SettlesBackToZero_WhenReleased()
    {
        using StarSystem system = Launched(out Ship ship);

        Fly(system, new ShipIntent { Strafe = new Vector2(1f, -1f) }, 5f);
        Assert.Equal(ShipDef.Scout.StrafeSpeed, LocalVelocity(ship).X, 1f);
        Assert.Equal(-ShipDef.Scout.StrafeSpeed, LocalVelocity(ship).Y, 1f);

        Fly(system, new ShipIntent(), 5f);
        Assert.Equal(0f, LocalVelocity(ship).X, 0.5f);
        Assert.Equal(0f, LocalVelocity(ship).Y, 0.5f);
    }

    [Fact]
    public void Turning_Stops_WhenReleased()
    {
        using StarSystem system = Launched(out Ship ship);
        Quaternion before = ship.Rotation;

        Fly(system, new ShipIntent { Turn = new Vector3(0f, 1f, 0f) }, 1f);
        Assert.True(ship.Spin.Length() > 1f, $"spin {ship.Spin}");

        Fly(system, new ShipIntent(), 2f);
        Assert.True(ship.Spin.Length() < 0.01f, $"spin {ship.Spin}");
        Assert.True(before.AngleTo(ship.Rotation) > 0.5f);
    }

    [Fact]
    public void Turning_KeepsTheSpeed_AndThePathFollowsTheNose()
    {
        using StarSystem system = Launched(out Ship ship);
        Fly(system, new ShipIntent { ThrottleChange = 1f }, 1f);
        Fly(system, new ShipIntent(), 6f);
        Assert.Equal(125f, ship.ForwardSpeed, 1f);
        Quaternion before = ship.Rotation;
        float slowest = float.MaxValue;
        float fastest = 0f;

        // Yaw and pitch together, well past a right angle.
        Fly(system, new ShipIntent { Turn = new Vector3(1f, 1f, 0f) }, 1.5f, () =>
        {
            slowest = MathF.Min(slowest, ship.ForwardSpeed);
            fastest = MathF.Max(fastest, ship.Velocity.Length());
        });
        Fly(system, new ShipIntent(), 1f);

        Assert.True(before.AngleTo(ship.Rotation) > Mathf.Pi / 2f, $"turned {before.AngleTo(ship.Rotation)}");
        Assert.True(slowest > 120f, $"forward speed fell to {slowest}");
        Assert.True(fastest < 130f, $"speed rose to {fastest}");
        Assert.Equal(125f, ship.ForwardSpeed, 1f);
        Assert.True(ship.Velocity.AngleTo(ship.Forward) < 0.01f, $"off the nose by {ship.Velocity.AngleTo(ship.Forward)}");
    }

    [Fact]
    public void Speed_NeverPassesTopSpeed()
    {
        using StarSystem system = Launched(out Ship ship);
        float fastest = 0f;

        Fly(system, new ShipIntent { ThrottleChange = 1f, Strafe = new Vector2(1f, 1f) }, 20f, () => fastest = MathF.Max(fastest, ship.Velocity.Length()));

        Assert.Equal(ShipDef.Scout.TopSpeed, fastest, 0.5f);
    }

    [Fact]
    public void TheShip_CannotFlyIntoThePlanet()
    {
        using StarSystem system = Launched(out Ship ship);
        // 300 m up, nose straight down at the surface, already at top speed.
        SpacePos above = system.Start().Center + new Vector3(0f, system.Start().Radius + 300f, 0f);
        Quaternion noseDown = new(Vector3.Right, -MathF.PI / 2f);
        Fly(system, new ShipIntent { ThrottleChange = 1f }, ShipDef.Scout.ThrottleSweepSeconds);
        system.MoveShip(above, noseDown, noseDown * Vector3.Forward * ShipDef.Scout.TopSpeed);
        double lowest = double.MaxValue;

        Fly(system, new ShipIntent(), 5f, () => lowest = Math.Min(lowest, system.Altitude));

        // The altitude is the ship's center: nose down, the hull reaches 5 m below it.
        Assert.True(lowest > ShipDef.Scout.HalfExtents.Z - 0.5, $"lowest altitude {lowest} m");
        Assert.True(system.InLandingZone);
    }

    [Fact]
    public void Hitting_ASmallRock_MovesIt()
    {
        using StarSystem system = Launched(out Ship ship);
        Rock rock = system.Rocks.First(r => r.Dynamic);
        Vector3 rockDrift = rock.Velocity;
        // 150 m away, aimed at it, flying at it at 100 m/s with the throttle holding 100 m/s.
        Fly(system, new ShipIntent { ThrottleChange = 1f }, 100f / ShipDef.Scout.TopSpeed * ShipDef.Scout.ThrottleSweepSeconds);
        Vector3 toward = new Vector3(0.2f, 0.1f, 1f).Normalized();
        Quaternion aim = new(Basis.LookingAt(-toward, Vector3.Up));
        SpacePos start = rock.Position + toward * 150f;
        system.MoveShip(start, aim, -toward * 100f);

        Fly(system, new ShipIntent(), 3f);

        Assert.True((rock.Velocity - rockDrift).Length() > 1f, $"rock velocity {rockDrift} to {rock.Velocity}");
    }

    [Fact]
    public void Systems_CreatedAndDestroyedInParallel_DoNotCrash()
    {
        Parallel.For(0, 8, seed =>
        {
            using var system = new StarSystem(seed);
            system.PlaceShipAtLaunch(ShipDef.Scout);
            system.Step(Tick);
        });
    }

    [Fact]
    public void FlyingFarFromTheStar_MovesTheShipSmoothly()
    {
        using StarSystem system = Launched(out Ship ship);
        Assert.True(SpacePos.Distance(ship.Position, SystemGenerator.StarPosition) >= 1e8);
        Fly(system, new ShipIntent { ThrottleChange = 1f }, 0.2f);
        Fly(system, new ShipIntent(), 6f);
        float speed = ship.ForwardSpeed;

        // At a steady speed every tick moves the ship the same distance, to well under a millimeter.
        double worst = 0.0;
        for (int i = 0; i < 60; i++)
        {
            SpacePos before = ship.Position;
            system.Step(Tick);
            worst = Math.Max(worst, Math.Abs(SpacePos.Distance(before, ship.Position) - speed * Tick));
        }
        Assert.True(worst < 1e-3, $"worst step error {worst} m");
    }

    [Fact]
    public void TheSameSeed_GivesTheSameRocks()
    {
        using var a = new StarSystem(42);
        using var b = new StarSystem(42);

        Assert.Equal(a.Rocks.Count, b.Rocks.Count);
        Assert.True(a.Rocks.Count > 250);
        Assert.All(a.Rocks.Zip(b.Rocks), pair => Assert.Equal(pair.First.Position, pair.Second.Position));
        // The field's near edge is 30 km ahead of the launch point.
        double nearest = a.Rocks.Min(r => SpacePos.Distance(r.Position, a.LaunchPoint()));
        Assert.InRange(nearest, SystemGenerator.FieldDistance - 200.0, SystemGenerator.FieldDistance + 3_000.0);
    }
}
