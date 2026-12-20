using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

// PROTOTYPE (throwaway): the flight sim flies, the wingman follows, and the gun's ray hits.
public class FlightSimPrototypeTests
{
    [Fact]
    public void TheShipFliesForward_AndTheWingmanKeepsUp()
    {
        using var sim = new FlightSim(seed: 1);
        PosD start = sim.Ship.Position;
        for (int i = 0; i < 90; i++)
        {
            sim.Intent = new ShipIntent { Thrust = new Vector3(0, 0, -1) };
            sim.Step();
        }
        Vector3 moved = sim.Ship.Position - start;
        Assert.True(moved.Z < -100f, $"moved {moved}");
        Assert.True(Mathf.Abs(moved.X) < 1f && Mathf.Abs(moved.Y) < 1f, $"moved {moved}");
        float gap = (sim.Wingman.Position - sim.Ship.Position).Length();
        Assert.True(gap < 40f, $"wingman {gap} m away");
        Assert.True(sim.LastStepMs < 20, $"{sim.LastStepMs} ms");
    }

    [Fact]
    public void TheGun_HitsTheAsteroidField()
    {
        using var sim = new FlightSim(seed: 1);
        bool hit = false;
        for (int i = 0; i < 120 && !hit; i++)
        {
            sim.Intent = new ShipIntent { Fire = true, Turn = new Vector3(0, 0.3f, 0) };
            sim.Step();
            hit = sim.LastShot!.Value.Hit;
        }
        Assert.True(hit);
    }
}
