using Godot;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>
/// Scouting a planet with no base: the player is the ship, hovering over the ground. It flies
/// straight where it is sent (<see cref="WalkTo"/>), over any terrain and into the fog, at
/// <see cref="ScoutSpeed"/>, and sees <see cref="ScoutSightFactor"/> times as far as on foot. Nothing
/// is built, harvested, or researched. Deploying an Outpost Kit (<see cref="DeployOutpostKit"/>)
/// places the HQ and its Landing Pad together, stocks the HQ, lands the ship on the pad, and ends
/// scouting. See docs/blueprints/space.md.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>How fast the ship flies while scouting, in world units a second: twice walking.</summary>
    public const float ScoutSpeed = 12f;

    /// <summary>How much farther the ship sees than the player on foot.</summary>
    public const float ScoutSightFactor = 1.5f;

    /// <summary>The cells between the HQ and its Landing Pad in a deployed kit.</summary>
    public const int KitPadGap = 3;

    /// <summary>Whether the planet is being scouted: landed on with no base yet.</summary>
    public bool Scouting { get; private set; }

    /// <summary>How far the player sees: <see cref="SightRadius"/>, wider while scouting.</summary>
    public float Sight => Scouting ? SightRadius * ScoutSightFactor : SightRadius;

    /// <summary>The ship comes down over the spawn to scout (every landing on a planet with no base).</summary>
    public void ArriveScouting()
    {
        StopWalking();
        Player.Position = SpawnPoint;
        EnsureChunksAroundPlayer();
        RevealAroundPlayer();
    }

    // A flight is the target itself, straight.
    private bool PlanFlight()
    {
        Player.Path.Clear();
        Vector3 target = Player.Target!.Value;
        Player.Path.Add(new Vector3(target.X, 0f, target.Z));
        _walkPlannedAt = ExploredCount;
        return true;
    }

    // Moves the ship straight along its flight at ScoutSpeed; it stops at the edge of a bounded map.
    private void Fly(double dt)
    {
        Vector3 p = Player.Position;
        Vector3 to = Player.Path[0] - p;
        to.Y = 0f;
        float distance = to.Length();
        float budget = ScoutSpeed * (float)dt;
        Vector3 next = distance <= budget ? Player.Path[0] : p + to / distance * budget;
        (int nx, int nz) = CellAt(next.X, next.Z);
        if (!InBounds(nx, nz))
        {
            StopWalking();
            return;
        }
        if (distance > 0f)
        {
            Player.Heading = new Vector2(to.X, to.Z) / distance;
        }
        Player.Position = new Vector3(next.X, p.Y, next.Z);
        if (distance <= budget)
        {
            Player.Path.Clear();
            Player.Target = null;
        }
    }

    /// <summary>
    /// Where a deployed kit's Landing Pad goes for an HQ at an anchor: <see cref="KitPadGap"/> cells
    /// off one side, centered on it. Facing South the pad is east of the HQ; the pair turns together.
    /// </summary>
    public static (int X, int Z) KitPadAnchor(int hqX, int hqZ, Facing facing)
    {
        (int w, int d) = BuildingDefs.For(BuildingType.Hq).Footprint(facing);
        (int pw, int pd) = BuildingDefs.For(BuildingType.LandingPad).Footprint(facing);
        return facing switch
        {
            Facing.South => (hqX + w + KitPadGap, hqZ + (d - pd) / 2),
            Facing.West => (hqX + (w - pw) / 2, hqZ + d + KitPadGap),
            Facing.North => (hqX - KitPadGap - pw, hqZ + (d - pd) / 2),
            _ => (hqX + (w - pw) / 2, hqZ - KitPadGap - pd)
        };
    }

    /// <summary>Whether a kit can be deployed with the HQ at an anchor: scouting, with both footprints placeable (explored, buildable, clear).</summary>
    public bool CanDeployOutpostKit(int hqX, int hqZ, Facing facing)
    {
        (int padX, int padZ) = KitPadAnchor(hqX, hqZ, facing);
        return Scouting && CanPlace(BuildingType.Hq, hqX, hqZ, facing) && CanPlace(BuildingType.LandingPad, padX, padZ, facing);
    }

    /// <summary>
    /// The HQ anchor nearest a point (the HQ centered on it) where a kit can be deployed facing a
    /// way, searching square rings out to <paramref name="reach"/> cells; null when none takes it.
    /// </summary>
    public (int X, int Z)? KitSpotNear(Vector3 point, Facing facing, int reach = 48)
    {
        (int w, int d) = BuildingDefs.For(BuildingType.Hq).Footprint(facing);
        (int cx, int cz) = CellAt(point.X, point.Z);
        int startX = cx - w / 2;
        int startZ = cz - d / 2;
        for (int ring = 0; ring <= reach; ring++)
        {
            for (int dx = -ring; dx <= ring; dx++)
            {
                for (int dz = -ring; dz <= ring; dz++)
                {
                    if (System.Math.Max(System.Math.Abs(dx), System.Math.Abs(dz)) != ring)
                    {
                        continue;
                    }
                    if (CanDeployOutpostKit(startX + dx, startZ + dz, facing))
                    {
                        return (startX + dx, startZ + dz);
                    }
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Deploys an Outpost Kit (the session takes it from the hold): the HQ and its Landing Pad stand
    /// at once, the kit's stock (<see cref="KitStock"/>) is in storage, the ship lands on the pad, and
    /// the planet is an outpost; scouting ends. Returns the HQ, or null when it cannot be deployed there.
    /// </summary>
    public Building? DeployOutpostKit(int hqX, int hqZ, Facing facing)
    {
        if (!CanDeployOutpostKit(hqX, hqZ, facing))
        {
            return null;
        }
        (int padX, int padZ) = KitPadAnchor(hqX, hqZ, facing);
        Building hq = AddBuilding(BuildingType.Hq, hqX, hqZ, facing);
        Building pad = AddBuilding(BuildingType.LandingPad, padX, padZ, facing);
        Scouting = false;
        IsOutpost = true;
        _revealedFrom = null;
        foreach (ResourceAmount amount in KitStock)
        {
            AddToStockpile(amount.Type, amount.Amount);
        }
        LandShipOnPad(pad);
        Raise(new SimEvent(SimEventKind.OutpostFounded)
        {
            BuildingId = hq.Id
        });
        return hq;
    }
}
