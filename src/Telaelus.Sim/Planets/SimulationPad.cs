using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets.Buildings;

namespace Telaelus.Sim.Planets;

/// <summary>
/// The anchors' landing pads, where trucks unload: the HQ's and each Outpost's, at its front. A
/// loaded truck drives to its drop-off's pad front (the spot just outside the anchor's front edge
/// in line with the pad), turns its tail to the entrance, and backs onto the pad; it unloads there,
/// then drives off nose first back to the front and heads home. One truck holds a pad at a time;
/// the others wait in a line in front of it, in the order they arrived (the order is kept in each
/// waiting truck's Timer, so saves need nothing new). The pad moves are short straight runs over
/// open ground, so the anchor's footprint stays solid to paths. When no path reaches the pad's
/// front, a truck unloads beside the anchor as before.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>How far in front of the pad a truck stops before backing on.</summary>
    public const float PadApproach = 2f;

    /// <summary>How far apart waiting trucks stand, nose to tail.</summary>
    public const float QueueSpacing = 1.8f;

    /// <summary>A backing truck's speed, as a share of its driving speed.</summary>
    public const float BackingSpeed = 0.5f;

    private const float AtSpot = 0.05f;

    /// <summary>An anchor's pad center on the ground (its definition's pad offset in front of its center).</summary>
    public static Vector3 PadOf(Building anchor) => anchor.Position + FrontOf(anchor) * anchor.Def.PadOffset;

    /// <summary>The HQ's pad center on the ground, or null with no HQ.</summary>
    public Vector3? HqPad => Hq is Building hq ? PadOf(hq) : null;

    /// <summary>Where a truck stops before backing onto an anchor's pad.</summary>
    private static Vector3 PadFront(Building anchor) => anchor.Position + FrontOf(anchor) * (anchor.Def.PadOffset + PadApproach);

    /// <summary>Where the waiting truck of a rank (0 is next) stands.</summary>
    private static Vector3 QueueSpot(Building anchor, int rank) => PadFront(anchor) + FrontOf(anchor) * (PadApproach + QueueSpacing * rank);

    /// <summary>The truck on an anchor's pad or backing on or pulling off it, if any.</summary>
    public Truck? PadHolderOf(Building anchor) => _trucks.FirstOrDefault(t => ReferenceEquals(t.DropOff, anchor) && OnPad(t));

    /// <summary>The truck on the HQ's pad, if any.</summary>
    public Truck? PadHolder => Hq is Building hq ? PadHolderOf(hq) : null;

    private static bool OnPad(Truck truck)
    {
        return truck.State is TruckState.BackingOnPad or TruckState.LeavingPad
            || (truck.State == TruckState.Unloading && truck.DropOff is Building anchor && truck.Position.DistanceTo(PadOf(anchor)) < 0.5f);
    }

    /// <summary>The trucks waiting for an anchor's pad, the next first.</summary>
    public IReadOnlyList<Truck> PadQueueOf(Building anchor) => _trucks
        .Where(t => t.State == TruckState.WaitingForPad && ReferenceEquals(t.DropOff, anchor))
        .OrderBy(t => t.Timer)
        .ToList();

    /// <summary>The trucks waiting for the HQ's pad, the next first.</summary>
    public IReadOnlyList<Truck> PadQueue => Hq is Building hq ? PadQueueOf(hq) : Array.Empty<Truck>();

    /// <summary>A loaded truck's way to its drop-off: to the pad's front, or beside the anchor when the front cannot be reached.</summary>
    private List<Vector3>? PathToDropOff(Truck truck, Building anchor)
    {
        Vector3 front = PadFront(anchor);
        (int x, int z) = CellAt(front.X, front.Z);
        if (FindPathTo(truck.Position, x, z, truck.Depot) is List<Vector3> path)
        {
            path.Add(front);
            return path;
        }
        return FindPathBeside(truck.Position, anchor, truck.Depot);
    }

    /// <summary>A truck has reached the end of its way to its drop-off: the pad's front, or a spot beside the anchor.</summary>
    private void ArriveAtDropOff(Truck truck)
    {
        if (truck.DropOff is not Building anchor || truck.Position.DistanceTo(PadFront(anchor)) > 0.5f)
        {
            StartUnloading(truck);
            return;
        }
        IReadOnlyList<Truck> queue = PadQueueOf(anchor);
        truck.State = TruckState.WaitingForPad;
        truck.Timer = queue.Count == 0 ? 0f : queue.Max(t => t.Timer) + 1f;
        truck.Heading = -FrontOf(anchor);
    }

    private static void StartUnloading(Truck truck)
    {
        truck.State = TruckState.Unloading;
        truck.Timer = truck.Amount * TruckDefs.LoadSecondsPerUnit;
    }

    /// <summary>
    /// A waiting truck backs into its place in the line, facing the anchor; the next one drives up to
    /// the pad's front once the pad is free, then turns and backs on.
    /// </summary>
    private void StepWaitingForPad(Truck truck, float dt)
    {
        if (truck.DropOff is not Building anchor)
        {
            StartUnloading(truck);
            return;
        }
        int rank = Math.Max(0, PadQueueOf(anchor).ToList().IndexOf(truck));
        if (rank == 0 && PadHolderOf(anchor) is null)
        {
            if (MoveStraight(truck, PadFront(anchor), dt, 1f, nose: true))
            {
                truck.State = TruckState.BackingOnPad;
                truck.Heading = FrontOf(anchor);
            }
            return;
        }
        Vector3 spot = QueueSpot(anchor, rank);
        if (truck.Position.DistanceTo(spot) > AtSpot)
        {
            // Into line facing the anchor: backing out to a spot further away, driving up to a nearer one.
            bool nearer = spot.DistanceTo(PadFront(anchor)) < truck.Position.DistanceTo(PadFront(anchor));
            MoveStraight(truck, spot, dt, nearer ? 1f : BackingSpeed, nose: nearer);
        }
    }

    /// <summary>Backs onto the pad, its tail to the entrance; unloads once there.</summary>
    private void StepBackingOnPad(Truck truck, float dt)
    {
        if (truck.DropOff is not Building anchor)
        {
            StartUnloading(truck);
            return;
        }
        if (MoveStraight(truck, PadOf(anchor), dt, BackingSpeed, nose: false))
        {
            truck.Heading = FrontOf(anchor);
            StartUnloading(truck);
        }
    }

    /// <summary>Drives off the pad to its front, nose first, then heads home.</summary>
    private void StepLeavingPad(Truck truck, float dt)
    {
        if (truck.DropOff is not Building anchor)
        {
            GoHome(truck);
            return;
        }
        if (MoveStraight(truck, PadFront(anchor), dt, 1f, nose: true))
        {
            GoHome(truck);
        }
    }

    /// <summary>
    /// Moves a truck straight toward a point at a share of its speed, facing the way it moves (nose)
    /// or the other way (backing); true on arrival.
    /// </summary>
    private bool MoveStraight(Truck truck, Vector3 to, float dt, float speed, bool nose)
    {
        Vector3 toward = to - truck.Position;
        float distance = toward.Length();
        float step = TruckDefs.Speed * speed * dt;
        if (distance > 1e-4f)
        {
            truck.Heading = nose ? toward / distance : -toward / distance;
        }
        if (distance <= step)
        {
            truck.Position = to;
            return true;
        }
        truck.Position += toward / distance * step;
        return false;
    }
}
