using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;
using System.Linq;

namespace Telaelus.Sim.Tests;

/// <summary>
/// The patrol's fight, flown by an armed test ship against the player's scripted Scout: evading
/// without flipping, holding a tail, the head-on pass, the reversal, and the fight's 3D geometry.
/// </summary>
public class DogfightTests
{
    private static readonly Vector3 North = Vector3.Forward;

    [Fact]
    public void Defensive_BreaksInAnArc_NeverFlipping()
    {
        // The patrol flies north at 300 m/s; the player is 600 m behind it, nose on it, as fast.
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at, Duel.Facing(North), North * 300f,
            at + -North * 600f, Duel.Facing(North), North * 300f);
        duel.Provoke();

        duel.Run(0.2f);
        Assert.Equal(Situation.Defensive, duel.Ai.Board.Situation);
        Assert.EndsWith("Defend/Evade", duel.Ai.Board.Branch);

        Vector3 halfSecondAgo = duel.AiBody.Velocity;
        int tick = 0;
        float clearedAt = float.NaN;
        duel.Run(3f, () =>
        {
            tick++;
            Ship ai = duel.AiBody;
            Assert.True(ai.Velocity.Length() > AiPilot.CombatSpeed, $"speed {ai.Velocity.Length():F0} at tick {tick}");
            Assert.True(Mathf.RadToDeg(ai.Forward.AngleTo(ai.Velocity)) < 90f, $"nose off velocity at tick {tick}");
            if (tick % 15 == 0)
            {
                float turned = Mathf.RadToDeg(halfSecondAgo.AngleTo(ai.Velocity));
                Assert.True(turned <= 60f, $"turned {turned:F0}° in half a second at tick {tick}");
                halfSecondAgo = ai.Velocity;
            }
            if (float.IsNaN(clearedAt) && duel.Angles.ItsNoseOnMe > 30f)
            {
                clearedAt = tick * Duel.Tick;
            }
        });
        Assert.False(float.IsNaN(clearedAt), "the player's nose stayed on the patrol for 3 s");
    }

    [Fact]
    public void Attack_HoldsTheTail_OfATargetFlyingACircle()
    {
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at + -North * 400f, Duel.Facing(North), North * 200f,
            at, Duel.Facing(North), North * 200f);
        duel.PlayerTurn = new Vector3(0f, 0.25f, 0f);
        duel.Provoke();

        duel.Run(2f);
        var distances = new List<float>();
        duel.Run(20f, () =>
        {
            Vector3 offset = duel.AiBody.Position - duel.Player.Position;
            Assert.True(offset.Dot(duel.Player.Forward) < 0f, "the patrol passed the target");
            distances.Add(offset.Length());
        });
        Assert.InRange(distances.Min(), 250f, 600f);
        Assert.InRange(distances.Max(), 250f, 600f);
        Assert.Equal(Situation.Offensive, duel.Ai.Board.Situation);
    }

    [Fact]
    public void HeadOn_PassesWide_ThenTurnsOntoTheTail()
    {
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at, Duel.Facing(North), North * 300f,
            at + North * 3_000f, Duel.Facing(-North), -North * 300f);
        duel.Provoke();

        float closest = float.MaxValue;
        float offensiveAt = float.NaN;
        int tick = 0;
        duel.Run(15f, () =>
        {
            tick++;
            closest = MathF.Min(closest, (float)SpacePos.Distance(duel.AiBody.Position, duel.Player.Position));
            // On the tail: Offensive, or Turning (tightening its turn onto the tail).
            if (float.IsNaN(offensiveAt) && duel.Ai.Board.Situation is Situation.Offensive or Situation.Turning
                && FightGeometry.Measure(duel.AiBody.Position, duel.AiBody.Forward, duel.Player.Position, duel.Player.Forward).OffItsTail < 90f)
            {
                offensiveAt = tick * Duel.Tick;
            }
        });
        Assert.True(closest >= 100f, $"passed {closest:F0} m apart");
        Assert.False(float.IsNaN(offensiveAt), "never got onto its tail within 15 s");
    }

    [Fact]
    public void HeadOn_FromSlightlyAbove_PassesAbove()
    {
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at + Vector3.Up * 50f, Duel.Facing(North), North * 300f,
            at + North * 3_000f, Duel.Facing(-North), -North * 300f);
        duel.Provoke();

        float closest = float.MaxValue;
        float heightAtClosest = 0f;
        duel.Run(8f, () =>
        {
            Vector3 offset = duel.AiBody.Position - duel.Player.Position;
            if (offset.Length() < closest)
            {
                closest = offset.Length();
                heightAtClosest = offset.Y;
            }
        });
        Assert.True(heightAtClosest > 100f, $"passed {heightAtClosest:F0} m above");
    }

    [Fact]
    public void AThreatThatOvershoots_TurnsTheDefensiveShipOffensive()
    {
        // The player closes from behind at 450 m/s on a patrol doing 200, and flies straight on.
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at, Duel.Facing(North), North * 200f,
            at + -North * 800f, Duel.Facing(North), North * 450f);
        duel.Provoke();

        duel.Run(0.2f);
        Assert.Equal(Situation.Defensive, duel.Ai.Board.Situation);
        bool offensive = false;
        duel.Run(12f, () => offensive |= duel.Ai.Board.Situation == Situation.Offensive);
        Assert.True(offensive, "never reversed onto the overshooting threat");
    }

    [Fact]
    public void Unarmed_NeverReachesTheFight_ItFlees()
    {
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Unarmed, at, Duel.Facing(North), North * 300f,
            at + -North * 600f, Duel.Facing(North), North * 300f);
        duel.Provoke();

        var branches = new HashSet<string>();
        duel.Run(10f, () => branches.Add(duel.Ai.Board.Branch));
        Assert.DoesNotContain(branches, b => b.Contains("Fight"));
        Assert.Contains("Grudge/Respond/Flee", branches);
    }

    // ---- The geometry of a fight, in 3D -----------------------------------

    private static FightGeometry.Angles From(Vector3 meToIt, Vector3 itsNose, Vector3 myNose)
    {
        SpacePos me = Duel.Open;
        return FightGeometry.Measure(me, myNose.Normalized(), me + meToIt, itsNose.Normalized());
    }

    [Fact]
    public void ANoseOnMe_IsDefensive_FromAboveBelowAndTheSide()
    {
        Vector3 myNose = North;
        foreach (Vector3 where in new[] { Vector3.Up, Vector3.Down, Vector3.Right, -North })
        {
            Vector3 meToIt = where * 1_000f;
            Assert.Equal(Situation.Defensive, FightGeometry.Enter(From(meToIt, -meToIt, myNose)));
        }
    }

    [Fact]
    public void AShipPassingOverhead_WithItsNoseElsewhere_IsNeutral()
    {
        Vector3 meToIt = Vector3.Up * 500f;
        Assert.Equal(Situation.Neutral, FightGeometry.Enter(From(meToIt, Vector3.Right, North)));
    }

    [Fact]
    public void BehindItsTail_NoseOnIt_IsOffensive()
    {
        Vector3 meToIt = North * 500f + Vector3.Up * 100f;
        Assert.Equal(Situation.Offensive, FightGeometry.Enter(From(meToIt, North, North)));
    }

    [Fact]
    public void TheBreakDirection_IsSquareToTheLineOfSight_AndNearestTheVelocity()
    {
        Vector3 line = new Vector3(0.3f, 0.8f, -0.5f).Normalized();
        Vector3 velocity = new Vector3(1f, 0.2f, 0.4f) * 300f;

        Vector3 direction = FightGeometry.BreakDirection(line, velocity)!.Value;

        Assert.Equal(0f, direction.Dot(line), 1e-4f);
        // Any other direction square to the line is farther from the velocity.
        for (int i = 0; i < 36; i++)
        {
            Vector3 other = new Quaternion(line, i * Mathf.Tau / 36f) * direction;
            Assert.True(other.AngleTo(velocity) >= direction.AngleTo(velocity) - 1e-4f);
        }
        Assert.Null(FightGeometry.BreakDirection(line, line * 300f));
    }

    [Fact]
    public void NearABoundary_TheSituationChanges_AtMostOncePerCommitment()
    {
        var situation = Situation.Neutral;
        double since = -10.0;
        var changes = new List<double>();
        for (int i = 0; i < 300; i++)
        {
            double now = i * 0.1;
            // Its nose wavers either side of 30° (and of 45°) every tick.
            float itsNose = i % 2 == 0 ? 25f : 50f;
            var angles = new FightGeometry.Angles(itsNose, 120f, 30f, 1_000f);
            Situation next = FightGeometry.Next(situation, since, now, angles);
            if (next != situation)
            {
                changes.Add(now);
                situation = next;
                since = now;
            }
        }
        Assert.NotEmpty(changes);
        for (int i = 1; i < changes.Count; i++)
        {
            Assert.True(changes[i] - changes[i - 1] >= FightGeometry.CommitSeconds - 1e-9);
        }
    }

    // ---- Turning fights (Dogfight) ---------------------------------------------

    [Fact]
    public void AgainstATightCircle_ItTurnsTheFight_AndBringsItsNoseOn_SlowingOnlyWhileTurning()
    {
        // The player circles at 200 m/s as tight as a patrol ship turns; the patrol starts across
        // the circle flying the other way round, where at combat speed its nose never comes on.
        SpacePos center = Duel.Open;
        float radius = 200f / ShipDef.Patrol.TurnRate;
        using var duel = new Duel(Duel.Armed, center + -Vector3.Right * radius, Duel.Facing(-North), -North * 200f,
            center + Vector3.Right * radius, Duel.Facing(North), North * 200f);
        duel.PlayerSpeed = 200f;
        duel.PlayerTurn = new Vector3(0f, ShipDef.Patrol.TurnRate, 0f);
        duel.Provoke();

        bool turned = false;
        float nearest = 180f;
        int tick = 0;
        duel.Run(30f, () =>
        {
            tick++;
            Ship ai = duel.AiBody;
            turned |= duel.Ai.Board.Situation == Situation.Turning;
            nearest = MathF.Min(nearest, Mathf.RadToDeg(ai.Forward.AngleTo(duel.Player.Position - ai.Position)));
            if (duel.Ai.Board.Situation != Situation.Turning && duel.Ai.Board.Goal != GoalKind.BreakCircle)
            {
                Assert.True(ai.Velocity.Length() > AiPilot.CombatSpeed - 15f, $"{ai.Velocity.Length():F0} m/s outside Turning at tick {tick}");
            }
        });
        Assert.True(turned, "never judged the fight Turning");
        Assert.True(nearest < 8f, $"the nose came no nearer than {nearest:F0}°");
    }

    [Fact]
    public void AnAiGunner_HoldsFire_PastItsGunRange()
    {
        // The player at rest dead ahead, beyond 1.2 km but well within the laser's reach.
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at, Duel.Facing(North), Vector3.Zero,
            at + North * 1_600f, Duel.Facing(North), Vector3.Zero, routeSpeed: 0f);
        duel.Provoke();
        duel.Run(0.4f);

        Assert.True(Laser.Range > 1_600f);
        Assert.DoesNotContain(duel.System.Effects, e => e.Kind == SpaceEffectKind.Shot && e.Owner == duel.Ai.TargetId);
    }

    [Fact]
    public void ANoseSweepingThroughTheAim_BetweenTwoTicks_IsASnapShot()
    {
        Vector3 Heading(float degrees) => new Quaternion(Vector3.Up, Mathf.DegToRad(degrees)) * North;

        // Both ends are 5° off, but the nose swept across the aim in between.
        float swept = Mathf.RadToDeg(AiGunner.SweepAngle(Heading(-5f), Heading(5f), North));
        Assert.True(swept < 0.01f, $"{swept:F2}°");
        // A sweep that stops short is as near as its nearer end.
        Assert.Equal(5f, Mathf.RadToDeg(AiGunner.SweepAngle(Heading(-15f), Heading(-5f), North)), 0.01f);
        // With no earlier nose, it is the nose now.
        Assert.Equal(5f, Mathf.RadToDeg(AiGunner.SweepAngle(Vector3.Zero, Heading(5f), North)), 0.01f);
    }

    [Fact]
    public void APersonality_IsTheSameForTheSameSeed_DiffersBetweenSeeds_AndStaysInItsBand()
    {
        AiSettings first = AiSettings.Default.WithPersonality(AiSettings.PersonalityStream(11));
        AiSettings again = AiSettings.Default.WithPersonality(AiSettings.PersonalityStream(11));
        AiSettings other = AiSettings.Default.WithPersonality(AiSettings.PersonalityStream(12));

        Assert.Equal(first, again);
        Assert.NotEqual(first, other);
        foreach (AiSettings s in new[] { first, other })
        {
            Assert.InRange(s.TurnSpeed, AiSettings.Default.TurnSpeed * 0.85f, AiSettings.Default.TurnSpeed * 1.15f);
            Assert.InRange(s.AimErrorDegrees, AiSettings.Default.AimErrorDegrees * 0.85f, AiSettings.Default.AimErrorDegrees * 1.15f);
            Assert.Equal(AiSettings.Default.GunRange, s.GunRange);
        }
    }

    [Fact]
    public void ShipsOfAPatrol_EachFlyTheirOwnPersonality()
    {
        using var system = new StarSystem(7);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        Patrol patrol = system.Patrols.First(p => p.Ships.Count >= 2);

        Assert.NotEqual(patrol.Ships[0].Settings, patrol.Ships[1].Settings);
        using var again = new StarSystem(7);
        again.PlaceShipAtLaunch(ShipDef.Scout);
        Assert.Equal(patrol.Ships[0].Settings, again.Patrols[patrol.Index].Ships[0].Settings);
    }
}
