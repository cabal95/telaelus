using System;
using System.Linq;
using Godot;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;
using Xunit;

namespace Telaelus.Sim.Tests;

/// <summary>Teams, grudges naming any ship, AI settings, and the arena's setup (space.md, "Teams"; bots.md, "AI arena").</summary>
public class ArenaTests
{
    private const float Tick = 1f / 30f;

    /// <summary>A system with the player's ship parked well away from the open-space spot the fights use.</summary>
    private static StarSystem Parked(int seed = 7)
    {
        var system = new StarSystem(seed);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        system.MoveShip(Duel.Open + new Vector3(0f, 40_000f, 0f), Quaternion.Identity, Vector3.Zero);
        return system;
    }

    private static void Step(StarSystem system, double seconds)
    {
        for (int i = 0; i < (int)Math.Round(seconds / Tick); i++)
        {
            system.Step(Tick);
        }
    }

    [Fact]
    public void Teams_ThePlayers_ThePatrols_AndArenasNumbered()
    {
        using StarSystem system = Parked();
        Patrol patrol = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open, Quaternion.Identity, Vector3.Zero, 0f);

        Assert.Equal(Team.Player, system.TeamOf(Blackboard.PlayerTarget));
        Assert.Equal(Team.Patrols, patrol.Team);
        Assert.Equal(Team.Patrols, system.TeamOf(patrol.Ships[0].TargetId));
        Assert.Null(system.TeamOf(Blackboard.NoTarget));
        Assert.Equal("Arena 1", Team.Arena(0).ToString());
        Assert.False(system.Hostile(Team.Patrols, Team.Player));
    }

    [Fact]
    public void AGrudge_CanNameAnAiShip()
    {
        using StarSystem system = Parked();
        // Near enough that the hunted patrol (which holds no grudge) stays awake.
        system.MoveShip(Duel.Open + new Vector3(0f, 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
        Patrol hunter = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open, Quaternion.Identity, Vector3.Forward * 150f, 0f);
        Patrol hunted = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open + new Vector3(0f, 0f, -800f), Quaternion.Identity, Vector3.Forward * 150f, 0f);
        AiShip ai = hunter.Ships[0];

        system.Provoke(ai, hunted.Ships[0].TargetId);
        Step(system, 1);

        Assert.NotNull(hunted.Ships[0].Ship);
        Assert.Same(hunted.Ships[0].Ship, AiSenses.Target(ai));
        Assert.StartsWith("Grudge/Respond/Fight", ai.Board.Branch);
    }

    [Fact]
    public void PatrolsInPlay_NeverFightEachOther_EvenWhenOnesBoltsLandOnTheOther()
    {
        using StarSystem system = Parked();
        // The player at rest 1 km ahead of a patrol ship (within its gun range), another patrol's
        // ship at rest in between.
        system.MoveShip(Duel.Open + new Vector3(0f, 0f, -1_000f), Quaternion.Identity, Vector3.Zero);
        Patrol shooter = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open, Quaternion.Identity, Vector3.Zero, 0f);
        Patrol between = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open + new Vector3(0f, 0f, -300f), Quaternion.Identity, Vector3.Zero, 0f);
        // No aim error, so its bolts go where it aims (its 5° would scatter them past the ship).
        shooter.Ships[0].Settings = shooter.Ships[0].Settings with
        {
            AimErrorDegrees = 0f
        };
        system.Provoke(shooter.Ships[0], Blackboard.PlayerTarget);

        Step(system, 2);

        AiShip struck = between.Ships[0];
        Assert.True(struck.Hull < ShipDef.Patrol.Hull, "the shooter's bolts should land on the ship in between");
        Assert.False(struck.Board.HasGrudge(system.Time));
        Assert.Equal("FollowRoute", struck.Board.Branch);
    }

    [Fact]
    public void ArenaTeams_FightEachOther_AndNotAThirdShipNearby()
    {
        using StarSystem system = Parked();
        ArenaFight fight = Arena.Place(system, new ArenaTeams(2, 2), Duel.Open, Arena.FightSeed(1, 3));
        Patrol third = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open + new Vector3(2_500f, 0f, 0f), Quaternion.Identity, Vector3.Zero, 0f);
        var firstIds = fight.Sides[0].Ships.Select(a => a.TargetId).ToHashSet();
        var secondIds = fight.Sides[1].Ships.Select(a => a.TargetId).ToHashSet();

        Assert.True(system.Hostile(fight.Sides[0].Team, fight.Sides[1].Team));
        Assert.NotEqual(fight.Sides[0].Team, fight.Sides[1].Team);
        for (int second = 0; second < 30; second++)
        {
            Step(system, 1);
            foreach (AiShip ai in fight.Sides[0].Ships.Where(a => !a.Destroyed))
            {
                Assert.Contains(ai.Board.Target, secondIds);
                Assert.True(ai.Board.HasGrudge(system.Time));
            }
            foreach (AiShip ai in fight.Sides[1].Ships.Where(a => !a.Destroyed))
            {
                Assert.Contains(ai.Board.Target, firstIds);
            }
        }
        Assert.DoesNotContain(fight.Ships, ai => ai.Board.Target == third.Ships[0].TargetId || ai.Board.Target == Blackboard.PlayerTarget);
    }

    [Fact]
    public void AnArenaShip_TurnsOnTheNextEnemy_WhenItsTargetIsDestroyed()
    {
        using StarSystem system = Parked();
        ArenaFight fight = Arena.Place(system, new ArenaTeams(1, 2), Duel.Open, Arena.FightSeed(1, 5));
        AiShip lone = fight.Sides[0].Ships[0];
        Step(system, 0.2);
        int first = lone.Board.Target;
        AiShip target = fight.Sides[1].Ships.First(a => a.TargetId == first);

        system.SetAiHull(target, 0f);
        Step(system, 0.2);

        AiShip other = fight.Sides[1].Ships.First(a => a != target);
        Assert.Equal(other.TargetId, lone.Board.Target);
        Assert.Null(fight.Winner);
        system.SetAiHull(other, 0f);
        Assert.Equal(0, fight.Winner);
    }

    [Fact]
    public void TheSameSeed_PlacesTheSameFight_InAnySystem()
    {
        using StarSystem a = Parked(7);
        using StarSystem b = Parked(99);
        ulong seed = Arena.FightSeed(4, 17);
        ArenaFight one = Arena.Place(a, new ArenaTeams(2, 1), Duel.Open, seed);
        ArenaFight two = Arena.Place(b, new ArenaTeams(2, 1), Duel.Open, seed);

        var left = one.Ships.ToList();
        var right = two.Ships.ToList();
        Assert.Equal(left.Count, right.Count);
        for (int i = 0; i < left.Count; i++)
        {
            Assert.True(SpacePos.Distance(left[i].Ship!.Position, right[i].Ship!.Position) < 1e-3);
            Assert.True(left[i].Ship!.Rotation.IsEqualApprox(right[i].Ship!.Rotation));
            Assert.Equal(left[i].Board.Random.State, right[i].Board.Random.State);
        }
        Assert.InRange(SpacePos.Distance(one.Sides[0].Ships[0].Ship!.Position, one.Sides[1].Ships[0].Ship!.Position), Arena.Separation - 1, Arena.Separation + 1);
    }

    [Fact]
    public void AScoutTeam_IsOneAiFlownScout()
    {
        using StarSystem system = Parked();
        ArenaFight fight = Arena.Place(system, ArenaTeams.Parse("scoutv2"), Duel.Open, 11);

        Assert.Single(fight.Sides[0].Ships);
        Assert.Equal(ShipDef.Scout.Name, fight.Sides[0].Ships[0].Def.Name);
        Assert.Equal(ShipDef.Scout.Hull, fight.Sides[0].Ships[0].Hull);
        Assert.Equal(2, fight.Sides[1].Ships.Count);
    }

    [Theory]
    [InlineData("1v1", 1, 1, false)]
    [InlineData("2V3", 2, 3, false)]
    [InlineData("scoutv2", 1, 2, true)]
    public void ArenaTeams_Parse(string text, int first, int second, bool scout)
    {
        Assert.Equal(new ArenaTeams(first, second, scout), ArenaTeams.Parse(text));
    }

    [Theory]
    [InlineData("4v1")]
    [InlineData("0v2")]
    [InlineData("2-2")]
    public void ArenaTeams_RefuseWhatCannotBePlaced(string text)
    {
        Assert.Throws<ArgumentException>(() => ArenaTeams.Parse(text));
    }

    [Fact]
    public void Settings_AreNamed_AndDefaultToTheConstants()
    {
        Assert.Equal(AiGunner.AimErrorDegrees, AiSettings.Default.AimErrorDegrees);
        Assert.Equal(AiPilot.CombatSpeed, AiSettings.Default.CombatSpeed);
        Assert.Equal(0f, AiSettings.Default.With("aimError", 0).AimErrorDegrees);
        Assert.Equal(1.0, AiSettings.Default.With("COMMITSECONDS", 1).CommitSeconds);
        Assert.Throws<ArgumentException>(() => AiSettings.Default.With("nope", 1));
        Assert.All(AiSettings.All, named => Assert.Equal(named.Get(AiSettings.Default) + 1, named.Get(named.Set(AiSettings.Default, named.Get(AiSettings.Default) + 1)), 5));
    }

    [Fact]
    public void ASetting_ReachesOnlyTheFirstTeam_AndChangesHowItFlies()
    {
        using StarSystem plain = Parked();
        using StarSystem changed = Parked();
        ulong seed = Arena.FightSeed(1, 2);
        ArenaFight a = Arena.Place(plain, new ArenaTeams(1, 1), Duel.Open, seed);
        ArenaFight b = Arena.Place(changed, new ArenaTeams(1, 1), Duel.Open, seed, AiSettings.Default.With("combatSpeed", 60));

        Assert.Equal(60f, b.Sides[0].Ships[0].Settings.CombatSpeed);
        Assert.Equal(AiSettings.Default.CombatSpeed, b.Sides[1].Ships[0].Settings.CombatSpeed);
        Step(plain, 8);
        Step(changed, 8);
        Assert.True(SpacePos.Distance(a.Sides[0].Ships[0].Ship!.Position, b.Sides[0].Ships[0].Ship!.Position) > 1);
    }

    [Fact]
    public void AShipThatFlees_IsOutOfTheFight_SoTheOtherSideWins()
    {
        using StarSystem system = Parked();
        ArenaFight fight = Arena.Place(system, new ArenaTeams(1, 1), Duel.Open, Arena.FightSeed(1, 1));
        Assert.Null(fight.Winner);

        fight.Sides[1].Ships[0].Board.Goal = GoalKind.Flee;
        Assert.Equal(0, fight.Winner);
    }
}
