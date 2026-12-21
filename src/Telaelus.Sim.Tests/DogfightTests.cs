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
            if (float.IsNaN(offensiveAt) && duel.Ai.Board.Situation == Situation.Offensive)
            {
                offensiveAt = tick * Duel.Tick;
            }
        });
        Assert.True(closest >= 100f, $"passed {closest:F0} m apart");
        Assert.False(float.IsNaN(offensiveAt), "never got Offensive within 15 s");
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
        using var duel = new Duel(ShipDef.Patrol, at, Duel.Facing(North), North * 300f,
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
}
