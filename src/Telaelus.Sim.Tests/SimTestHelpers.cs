using System.Linq;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

/// <summary>
/// Shared helpers and known coordinates from the fixed test map (see
/// Simulation.GenerateTerrain and SpawnInitialFields). Fine-cell coordinates are
/// map-cell coordinates times 4.
/// </summary>
internal static class SimTestHelpers
{
    public const double TickSeconds = 1.0 / 30.0;

    // Clear grass in the north-west forest (fine x 0..23, z 0..11 have no water, mountain, or field),
    // room for two 8 x 8 buildings side by side.
    public const int ClearX = 2;
    public const int ClearZ = 2;

    // A 6 x 6 Water Pump spot on the south shore of the pond (fine x 36..47, z 20..27), facing North,
    // in the HQ's coverage.
    public const int PondPumpX = 36;
    public const int PondPumpZ = 28;

    /// <summary>North if a building fits there facing North, else the first facing that fits (a pump turns to its water).</summary>
    public static Facing FirstFacing(Simulation sim, BuildingType type, int x, int z)
    {
        Facing[] facings = { Facing.North, Facing.East, Facing.South, Facing.West };
        return facings.FirstOrDefault(facing => sim.CanPlace(type, x, z, facing));
    }

    /// <summary>Queues an order at a processor large enough to keep it crafting for the whole test.</summary>
    public static Building Order(Simulation sim, Building building, int recipe = 0, int count = 10000)
    {
        Assert.True(sim.QueueCraft(building.Id, recipe, count));
        return building;
    }

    /// <summary>Steps the sim for a number of fixed ticks with the current intent.</summary>
    public static void Ticks(Simulation sim, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            sim.Step(TickSeconds);
        }
    }

    /// <summary>Steps the sim for roughly the given number of seconds.</summary>
    public static void Seconds(Simulation sim, double seconds)
    {
        Ticks(sim, (int)System.Math.Ceiling(seconds / TickSeconds));
    }

    /// <summary>The field occupying a map cell (by its center fine cell).</summary>
    public static ResourceField FieldAtMapCell(Simulation sim, int mapX, int mapZ)
    {
        ResourceField? field = sim.FieldAt(mapX * Simulation.FineCellsPerMapCell, mapZ * Simulation.FineCellsPerMapCell);
        Assert.NotNull(field);
        return field;
    }

    /// <summary>An extractor's one worked field, or null when it works none (it fails when it works several).</summary>
    public static ResourceField? OnlyWorked(Building building)
    {
        return building.WorkedFields.Values.SingleOrDefault();
    }

    /// <summary>What has been gathered or made of a resource: the stockpile plus every building's output buffer.</summary>
    public static float Gathered(Simulation sim, ResourceType type)
    {
        float total = Stock(sim, type);
        foreach (Building building in sim.Buildings)
        {
            building.Output.TryGetValue(type, out float buffered);
            total += buffered;
        }
        return total;
    }

    /// <summary>The empty map's far corner from the HQ: a spot past the HQ's 80 coverage (about 94 from its center at (89, 10)).</summary>
    public const int FarX = 6;
    public const int FarZ = 84;

    /// <summary>
    /// Brings a spot onto the HQ network: unless the HQ already covers it (within 76 of its center,
    /// inside its 80), places one Small Hub (free, through the debug tools) on the line from the HQ
    /// to the point, 12 units short of it so it stays off the building there, and never past 99 from
    /// the HQ (inside its 100 hub reach); its 32 coverage then reaches the point. It takes one of
    /// the HQ's slots. Call it after placing the buildings it serves.
    /// </summary>
    public static void Connect(Simulation sim, float x, float z)
    {
        Building hq = System.Linq.Enumerable.First(sim.Buildings, b => b.Type == BuildingType.Hq);
        var target = new Vector3(x, 0f, z);
        float distance = hq.Position.DistanceTo(target);
        if (distance <= 76f)
        {
            return;
        }
        Vector3 step = hq.Position + (target - hq.Position).Normalized() * Mathf.Min(distance - 12f, 99f);
        Building hub = PlaceHubNear(sim, step, hq);
        ConnectHubs.GetOrCreateValue(sim).Add(hub.Id);
    }

    /// <summary>
    /// Places Burner Generators (6 x 6, 35 Power each) side by side westward from an anchor; by
    /// default along the empty map's north edge from (78, 0), where the HQ covers up to nine (x 30
    /// to 83, z 0 to 5).
    /// </summary>
    public static Building[] Burners(Simulation sim, int count, int x = 78, int z = 0)
    {
        var burners = new Building[count];
        for (int i = 0; i < count; i++)
        {
            burners[i] = sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, x - 6 * i, z, Facing.North);
        }
        return burners;
    }

    /// <summary>Places a building and connects it to the HQ's network (collectors work only online).</summary>
    public static Building PlaceOnline(Simulation sim, BuildingType type, int x, int z, Facing facing = Facing.North, int level = 1)
    {
        Building building = sim.Debug.PlaceBuilding(type, x, z, facing, level);
        if (!building.Online)
        {
            Connect(sim, building.Position.X, building.Position.Z);
        }
        return building;
    }

    /// <summary>Destroys every Small Hub <see cref="Connect"/> placed (network buildings cannot be switched off), taking what only they covered offline.</summary>
    public static void Disconnect(Simulation sim)
    {
        foreach (Building hub in ConnectedHubs(sim))
        {
            Assert.True(sim.TryDestroyBuilding(hub.Id));
        }
    }

    private static Building PlaceHubNear(Simulation sim, Vector3 point, Building hq)
    {
        // A Small Hub is 4 x 4, so anchoring it 2 cells back puts its center on the point.
        (int cx, int cz) = Simulation.CellAt(point.X - 2f, point.Z - 2f);
        for (int ring = 0; ring <= 4; ring++)
        {
            for (int dx = -ring; dx <= ring; dx++)
            {
                for (int dz = -ring; dz <= ring; dz++)
                {
                    var center = new Vector3(cx + dx + 2f, 0f, cz + dz + 2f);
                    if (center.DistanceTo(hq.Position) <= 100f && sim.CanPlace(BuildingType.SmallHub, cx + dx, cz + dz, Facing.North))
                    {
                        return sim.Debug.PlaceBuilding(BuildingType.SmallHub, cx + dx, cz + dz, Facing.North);
                    }
                }
            }
        }
        throw new System.InvalidOperationException($"no free cell for a hub near ({point.X}, {point.Z})");
    }

    /// <summary>Stands on a building and holds the harvest input until its output buffer is empty or storage is full.</summary>
    public static void CollectByHand(Simulation sim, Building building)
    {
        Teleport(sim, building.Position.X, building.Position.Z);
        sim.Intent = new PlayerIntent
        {
            Harvest = true
        };
        // Step once first, so the interaction target is this building before checking it.
        sim.Step(TickSeconds);
        for (int i = 0; i < 30 * 60 && building.OutputCount > 0f && !sim.InteractBlocked; i++)
        {
            sim.Step(TickSeconds);
        }
        sim.Intent = default;
    }

    /// <summary>The HQ, which every world places at start.</summary>
    public static Building Hq(Simulation sim)
    {
        return System.Linq.Enumerable.Single(sim.Buildings, b => b.Type == BuildingType.Hq);
    }

    /// <summary>Every building but the HQ, which every world places at start.</summary>
    /// <summary>The Small Hubs <see cref="Connect"/> placed, per sim, which <see cref="Placed"/> leaves out.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Simulation, System.Collections.Generic.HashSet<int>> ConnectHubs = new();

    /// <summary>The Small Hubs <see cref="Connect"/> placed in a sim.</summary>
    public static System.Collections.Generic.List<Building> ConnectedHubs(Simulation sim)
    {
        System.Collections.Generic.HashSet<int> ids = ConnectHubs.GetOrCreateValue(sim);
        return System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(sim.Buildings, b => ids.Contains(b.Id)));
    }

    /// <summary>Every building but the HQ and the hubs <see cref="Connect"/> placed.</summary>
    public static System.Collections.Generic.List<Building> Placed(Simulation sim)
    {
        System.Collections.Generic.HashSet<int> hubs = ConnectHubs.GetOrCreateValue(sim);
        return System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(sim.Buildings, b => b.Type != BuildingType.Hq && !hubs.Contains(b.Id)));
    }

    public static float Stock(Simulation sim, ResourceType type)
    {
        sim.Stockpile.TryGetValue(type, out float amount);
        return amount;
    }

    public static void Teleport(Simulation sim, float x, float z)
    {
        sim.Player.Position = new Vector3(x, 0f, z);
    }
}
