using System;
using System.Linq;
using Godot;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Tests;

/// <summary>The pilot and the body it flies: one turn rate in every direction, arriving, pointing the nose, and avoiding rocks.</summary>
public class AiPilotTests
{
    private const float Tick = Duel.Tick;

    private static float TurnedInOneSecond(ShipDef def, Vector3 turn)
    {
        using var system = new StarSystem(7);
        system.PlaceShipAtLaunch(def);
        system.MoveShip(Duel.Open, Quaternion.Identity, Vector3.Zero);
        Quaternion start = system.Ship!.Rotation;
        system.Intent = new ShipIntent
        {
            Turn = turn
        };
        for (int i = 0; i < 30; i++)
        {
            system.Step(Tick);
        }
        return Mathf.RadToDeg((system.Ship!.Rotation * start.Inverse()).GetAngle());
    }

    [Theory]
    [InlineData("Scout")]
    [InlineData("Patrol")]
    public void ADiagonalTurn_IsNoFasterThanAStraightOne(string type)
    {
        ShipDef def = type == "Scout" ? ShipDef.Scout : ShipDef.Patrol;

        float straight = TurnedInOneSecond(def, new Vector3(1f, 0f, 0f));
        float diagonal = TurnedInOneSecond(def, new Vector3(1f, 1f, 0f));

        Assert.True(straight > 30f);
        Assert.InRange(diagonal, straight * 0.98f, straight * 1.02f);
    }

    /// <summary>A patrol of one whose route stands still at a point, its ship moved elsewhere at rest: it returns to the point.</summary>
    private static Duel Parked(SpacePos point, SpacePos start, Quaternion facing)
    {
        var duel = new Duel(ShipDef.Patrol, point, Quaternion.Identity, Vector3.Zero,
            point + new Vector3(0f, 0f, 10_000f), Quaternion.Identity, Vector3.Zero, routeSpeed: 0f);
        duel.System.MoveAiShip(duel.Ai, start, facing, Vector3.Zero);
        return duel;
    }

    [Fact]
    public void Arrive_StopsOnThePoint_WithoutOvershooting()
    {
        SpacePos point = Duel.Open;
        SpacePos start = point + new Vector3(3_000f, 0f, 0f);
        using Duel duel = Parked(point, start, Quaternion.Identity);
        Vector3 approach = (point - start).Normalized();

        float overshoot = 0f;
        duel.Run(60f, () => overshoot = MathF.Max(overshoot, (duel.AiBody.Position - point).Dot(approach)));

        Assert.True(overshoot <= 60f, $"overshot by {overshoot:F1} m");
        Assert.True(SpacePos.Distance(duel.AiBody.Position, point) < 5.0, $"stopped {SpacePos.Distance(duel.AiBody.Position, point):F1} m off");
        Assert.True(duel.AiBody.Velocity.Length() < 1f);
    }

    [Fact]
    public void TheNose_SettlesOnItsDirection_InUnderThreeSeconds_WithoutOscillating()
    {
        SpacePos point = Duel.Open;
        // The point is 120° off the nose (the nose is -z; the point is to the right and behind).
        Vector3 toPoint = new Quaternion(Vector3.Up, Mathf.DegToRad(-120f)) * Vector3.Forward;
        SpacePos start = point + -toPoint * 5_000f;
        using Duel duel = Parked(point, start, Quaternion.Identity);

        float settledAt = float.NaN;
        float worstAfter = 0f;
        int tick = 0;
        duel.Run(5f, () =>
        {
            tick++;
            float off = Mathf.RadToDeg(duel.AiBody.Forward.AngleTo(point - duel.AiBody.Position));
            if (float.IsNaN(settledAt))
            {
                if (off < 1f)
                {
                    settledAt = tick * Tick;
                }
            }
            else
            {
                worstAfter = MathF.Max(worstAfter, off);
            }
        });

        Assert.True(settledAt < 3f, $"settled at {settledAt:F2} s");
        Assert.True(worstAfter < 2f, $"swung back {worstAfter:F1}° off");
    }

    [Fact]
    public void Avoidance_FliesPastARockOnThePath_WithoutTouchingIt()
    {
        using var probe = new StarSystem(7);
        Rock rock = probe.Rocks.Where(r => r.Field == 0 && !r.Dynamic)
            .OrderByDescending(r => r.Points.Max(p => p.Length())).First();
        Vector3 up = SystemGenerator.LaunchRotation * Vector3.Up;
        SpacePos goal = rock.Position + up * 1_500f;
        SpacePos start = rock.Position + -up * 1_500f;

        var duel = new Duel(ShipDef.Patrol, goal, Quaternion.Identity, Vector3.Zero,
            rock.Position + new Vector3(5_000f, 0f, 0f), Quaternion.Identity, Vector3.Zero, routeSpeed: 0f);
        using (duel)
        {
            duel.System.MoveAiShip(duel.Ai, start, Duel.Facing(up, Vector3.Forward), up * 200f);
            double closest = double.MaxValue;
            duel.Run(25f, () => closest = Math.Min(closest, SpacePos.Distance(duel.AiBody.Position, rock.Position)));

            Assert.Equal(0, duel.Ai.Collisions);
            Assert.True(closest < 1_000.0, "never came near the rock");
            Assert.True(SpacePos.Distance(duel.AiBody.Position, goal) < 50.0, "never reached the far side");
        }
    }
}
