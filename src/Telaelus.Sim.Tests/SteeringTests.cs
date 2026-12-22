using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Sim.Tests;

/// <summary>Steering the player with a stick (<see cref="PlayerIntent.Move"/>; player.md).</summary>
public class SteeringTests
{
    private static Simulation EmptyMap(bool fog = false)
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap(fog);
        return sim;
    }

    private static void Steer(Simulation sim, float x, float z, int ticks)
    {
        sim.Intent = new PlayerIntent
        {
            Move = new Vector2(x, z)
        };
        SimTestHelpers.Ticks(sim, ticks);
        sim.Intent = new PlayerIntent();
    }

    [Fact]
    public void Steering_MovesStraightAtThePlayersSpeed()
    {
        Simulation sim = EmptyMap();
        SimTestHelpers.Teleport(sim, 30.3f, 30.7f);

        Steer(sim, 1f, -1f, 15);

        // Half a second at 6 units a second, along the diagonal, from off a cell's center.
        float along = 3f / Mathf.Sqrt(2f);
        Assert.Equal(30.3f + along, sim.Player.Position.X, 3);
        Assert.Equal(30.7f - along, sim.Player.Position.Z, 3);
        Assert.False(sim.Player.Walking);
    }

    [Fact]
    public void Steering_HeadsTheWayItMoves_AndLettingGoStops()
    {
        Simulation sim = EmptyMap();
        SimTestHelpers.Teleport(sim, 30.5f, 30.5f);

        sim.Intent = new PlayerIntent
        {
            Move = new Vector2(0.2f, 0f)
        };
        SimTestHelpers.Ticks(sim, 15);
        Assert.Equal(new Vector2(1f, 0f), sim.Player.Heading);
        Assert.Equal(33.5f, sim.Player.Position.X, 3);

        sim.Intent = new PlayerIntent();
        SimTestHelpers.Ticks(sim, 15);
        Assert.Equal(Vector2.Zero, sim.Player.Heading);
        Assert.Equal(33.5f, sim.Player.Position.X, 3);
    }

    [Fact]
    public void Steering_EndsAWalkToAPoint()
    {
        Simulation sim = EmptyMap();
        SimTestHelpers.Teleport(sim, 30.5f, 30.5f);
        sim.WalkTo(40.5f, 30.5f);

        Steer(sim, 0f, 1f, 6);
        SimTestHelpers.Ticks(sim, 30);

        Assert.False(sim.Player.Walking);
        Assert.Equal(30.5f, sim.Player.Position.X, 3);
        Assert.Equal(31.7f, sim.Player.Position.Z, 3);
    }

    [Fact]
    public void Steering_IntoABuilding_StopsShortOfIt()
    {
        Simulation sim = EmptyMap();
        // A Smelter whose west face is x = 33.
        sim.Debug.PlaceBuilding(BuildingType.Smelter, 33, 27, Facing.North);
        SimTestHelpers.Teleport(sim, 30.5f, 30.5f);

        Steer(sim, 1f, 0f, 60);

        // Within one tick's step (0.2) of the margin: a step that would cross it is not taken.
        Assert.InRange(sim.Player.Position.X, 33f - Simulation.SteerMargin - 0.2f, 33f - Simulation.SteerMargin);
        Assert.Equal(30.5f, sim.Player.Position.Z, 3);
    }

    [Fact]
    public void Steering_AtAnAngleIntoABuilding_SlidesAlongIt()
    {
        Simulation sim = EmptyMap();
        sim.Debug.PlaceBuilding(BuildingType.Smelter, 33, 27, Facing.North);
        SimTestHelpers.Teleport(sim, 32.5f, 30.5f);

        Steer(sim, 1f, 1f, 15);

        // Blocked along x at once, the player slides along z at the diagonal's share of the speed.
        Assert.True(sim.Player.Position.X < 33f - Simulation.SteerMargin + 0.01f);
        Assert.Equal(30.5f + 3f / Mathf.Sqrt(2f), sim.Player.Position.Z, 1);
    }

    [Fact]
    public void Steering_NeverEntersTheFog()
    {
        Simulation sim = EmptyMap(fog: true);
        SimTestHelpers.Ticks(sim, 1);
        Vector3 start = sim.Player.Position;

        Steer(sim, -1f, 0f, 30 * 60);

        (int x, int z) = Simulation.CellAt(sim.Player.Position.X, sim.Player.Position.Z);
        Assert.True(sim.IsExplored(Simulation.MapCellOf(x), Simulation.MapCellOf(z)));
        Assert.True(sim.Player.Position.X < start.X - 5f);
    }
}
