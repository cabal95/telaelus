using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets.Buildings;

/// <summary>What a building does on the network (see Simulation.RecomputeNetwork).</summary>
public enum NetworkRole
{
    None,

    /// <summary>The HQ or an Outpost: it covers buildings near it and holds hub slots for the hubs within its reach.</summary>
    Anchor,

    /// <summary>A Small, Medium, or Large Hub: it links only to an anchor, taking one of its slots, and covers buildings near it.</summary>
    Hub,

    /// <summary>A Relay: it links to anchors and other Relays over a long distance, never to hubs.</summary>
    Relay
}

/// <summary>What a building does for storage.</summary>
public enum StorageRole
{
    None,

    /// <summary>The HQ: every per-type resource's HQ base, and its Cargo pool.</summary>
    Hq,

    /// <summary>A Silo: its chosen Bulk resource's Silo step.</summary>
    Silo,

    /// <summary>A Stockyard, Tank Farm, or Vault: the class step of every resource in its class.</summary>
    ClassStore,

    /// <summary>A Warehouse: its Cargo pool.</summary>
    Warehouse
}

/// <summary>
/// Static definition of a building type: its display name, its footprint in fine
/// cells (width along X and depth along Z when facing North), its cost (paid from
/// the stockpile when placed), its speed (an extractor's time per unit is the
/// deposit's gather time divided by it; every building is base level today), and
/// for an extractor, the deposit types it works and its work radius in world units.
/// Its placement rule and the capacity it draws and supplies belong here too.
/// </summary>
public sealed record BuildingDef(
    string Name,
    int Width,
    int Depth,
    IReadOnlyList<ResourceAmount> Cost,
    IReadOnlyList<ResourceType> Works,
    float WorkRadius)
{
    /// <summary>The speed of a level 1 building, the base every speed part adds to (100%).</summary>
    public const float BaseSpeed = 1f;

    public float Speed { get; init; } = BaseSpeed;

    /// <summary>What it does for storage; a class store raises <see cref="StoresClass"/>.</summary>
    public StorageRole Storage { get; init; } = StorageRole.None;

    public StorageClass StoresClass { get; init; } = StorageClass.Unlimited;

    /// <summary>The Cargo it adds to the pool (the HQ and Warehouses).</summary>
    public float CargoPool { get; init; }

    /// <summary>A permanent building (the HQ) cannot be switched off or destroyed.</summary>
    public bool Permanent { get; init; }

    /// <summary>Whether the player can place it (it is in the build menu); the world places the HQ.</summary>
    public bool Buildable { get; init; } = true;

    /// <summary>What it does on the network: an anchor, a hub, a Relay, or nothing.</summary>
    public NetworkRole Network { get; init; } = NetworkRole.None;

    /// <summary>A network building's coverage radius: buildings whose footprint comes this close to its center join the network.</summary>
    public float CoverageRadius { get; init; }

    /// <summary>A Relay's link radius: a Relay links to an anchor or another Relay whose center is this close.</summary>
    public float LinkRadius { get; init; }

    /// <summary>An anchor's hub reach: a hub links to it when their centers are this close.</summary>
    public float HubReach { get; init; }

    /// <summary>An anchor's hub slots before research (see Simulation.SlotsOf).</summary>
    public int HubSlots { get; init; }

    /// <summary>How far in front of an anchor's center its landing pad is, where trucks unload.</summary>
    public float PadOffset { get; init; }

    /// <summary>Whether it is a network building (an anchor, a hub, or a Relay); these cannot be switched off.</summary>
    public bool IsHub => Network != NetworkRole.None;

    public bool IsAnchor => Network == NetworkRole.Anchor;

    public bool IsRelay => Network == NetworkRole.Relay;

    /// <summary>A hub that takes an anchor's slot (a Small, Medium, or Large Hub).</summary>
    public bool TakesSlot => Network == NetworkRole.Hub;

    /// <summary>How many units its output buffer holds (extractors and processors; 0 for none).</summary>
    public float OutputBuffer { get; init; }

    /// <summary>
    /// Its tier, 1 to 4: tier 1 is buildable from the start, and each higher tier once its unlock
    /// research is complete (see <see cref="Simulation.UnlockedTier"/>). A tier N building makes tier
    /// N items.
    /// </summary>
    public int Tier { get; init; } = 1;

    private static readonly IReadOnlyDictionary<CapacityType, float> NoCapacity = new Dictionary<CapacityType, float>();

    /// <summary>The capacity it reserves while switched on and online, by type (a consumer).</summary>
    public IReadOnlyDictionary<CapacityType, float> Draws { get; init; } = NoCapacity;

    /// <summary>The capacity it supplies while it runs online, by type (a provider).</summary>
    public IReadOnlyDictionary<CapacityType, float> Supplies { get; init; } = NoCapacity;

    public bool IsProvider => Supplies.Count > 0;

    public float Draw(CapacityType type)
    {
        return Draws.TryGetValue(type, out float amount) ? amount : 0f;
    }

    public float Supply(CapacityType type)
    {
        return Supplies.TryGetValue(type, out float amount) ? amount : 0f;
    }

    /// <summary>Whether it has a fuel slot and burns fuel to work (the Smelter, the Burner Generator).</summary>
    public bool BurnsFuel { get; init; }

    /// <summary>The fuels a burner takes, longest-burning first (a fire's Coal, Charcoal, and Wood; a Fission Reactor's Fuel Rods).</summary>
    public IReadOnlyList<ResourceType> Fuels { get; init; } = ResourceDefs.Combustibles;

    /// <summary>A provider whose supply follows the daylight (the Solar Array).</summary>
    public bool Solar { get; init; }

    /// <summary>The Power a Battery Bank stores, in Power-seconds (0 for anything else).</summary>
    public float StoreCapacity { get; init; }

    /// <summary>The most Power a Battery Bank takes in or gives out.</summary>
    public float StoreRate { get; init; }

    /// <summary>A Research Lab: it adds to the research speed while it works.</summary>
    public bool Researches { get; init; }

    public Placement Placement { get; init; } = Placement.Standard;

    /// <summary>How many trucks it holds (a Depot); its first comes with it.</summary>
    public int TruckSlots { get; init; }

    /// <summary>Seconds per unit for a collector with no field (the Quarry; a deep level on a worked-out cell or motherlode).</summary>
    public float ProduceSeconds { get; init; }

    /// <summary>
    /// A deep level's worked-out deposits (the Deep Mine, the Deep Well): with no live field in range, it
    /// works a worked-out cell of one of these, or a motherlode it works, beside it (see
    /// Simulation.DeepSiteAround), one unit every <see cref="ProduceSeconds"/>.
    /// </summary>
    public IReadOnlyList<ResourceType> DeepSites { get; init; } = Array.Empty<ResourceType>();

    /// <summary>A deep level: an extractor that falls back to the worked-out cells and motherlodes around it.</summary>
    public bool IsDeep => IsExtractor && ProduceSeconds > 0f;

    /// <summary>A Forester's plot: the Wood its field grows to, the seconds it grows, and the seconds it stands bare after it is cut.</summary>
    public (float Amount, float GrowSeconds, float RegrowSeconds)? Plot { get; init; }

    /// <summary>A collector: it fills its output buffer, from fields (an extractor) or on its own.</summary>
    public bool IsCollector => IsExtractor || ProduceSeconds > 0f;


    public bool IsExtractor => Works.Count > 0;

    /// <summary>
    /// What an extractor multiplies a deposit's gather time by: the Mine and Lumber Camp families take
    /// twice it, while hand gathering and other extractors take it as it is.
    /// </summary>
    public float GatherTimeFactor { get; init; } = 1f;

    /// <summary>Seconds this extractor takes per unit of a deposit at 100% speed.</summary>
    public float UnitSeconds(ResourceType type)
    {
        return (ResourceDefs.For(type).GatherSeconds ?? throw new InvalidOperationException($"{type} has no gather time"))
            * GatherTimeFactor;
    }

    /// <summary>
    /// Seconds it takes to build (and to build each upgrade), by footprint: 6 for a 4 x 4, 8 for a
    /// 6 x 6, 10 for an 8 x 8, 12 for a 10 x 10, and 16 for anything bigger (the Shipyard).
    /// </summary>
    public float BuildSeconds => Math.Max(Width, Depth) switch
    {
        <= 4 => 6f,
        <= 6 => 8f,
        <= 8 => 10f,
        <= 10 => 12f,
        _ => 16f
    };

    /// <summary>Whether its construction scene is a steel frame and crane: its cost holds something other than Wood, Stone, or Lumber.</summary>
    public bool UsesCrane => Cost.Any(cost => cost.Type is not (ResourceType.Wood or ResourceType.Stone or ResourceType.Lumber));

    /// <summary>The footprint size for a facing; East and West swap width and depth.</summary>
    public (int Width, int Depth) Footprint(Facing facing)
    {
        return facing is Facing.East or Facing.West ? (Depth, Width) : (Width, Depth);
    }

    /// <summary>World-space center of the footprint placed at an anchor with a facing.</summary>
    public Vector3 Center(int anchorX, int anchorZ, Facing facing)
    {
        (int width, int depth) = Footprint(facing);
        return new Vector3(anchorX + width * 0.5f, 0f, anchorZ + depth * 0.5f);
    }
}

/// <summary>The definition table for every building type.</summary>
public static class BuildingDefs
{
    // The Mine family: Mine, Drill Rig, Deep Mine.
    private static readonly BuildingDef Mine = new("Mine", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 25f),
        new(ResourceType.Stone, 15f)
    }, new[]
    {
        ResourceType.IronOre,
        ResourceType.CopperOre,
        ResourceType.Coal,
        ResourceType.Stone,
        ResourceType.Bauxite,
        ResourceType.Quartz,
        ResourceType.Limestone,
        ResourceType.Sulfur,
        ResourceType.TitaniumOre
    }, 14f)
    {
        GatherTimeFactor = 2f,
        OutputBuffer = 20f
    };
    private static readonly BuildingDef SandPit = new("Sand Pit", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 20f),
        new(ResourceType.Stone, 10f)
    }, new[]
    {
        ResourceType.Sand
    }, 14f)
    {
        OutputBuffer = 20f
    };
    // The Lumber Camp family: Lumber Camp, Lumber Mill, Advanced Lumber Mill.
    private static readonly BuildingDef LumberCamp = new("Lumber Camp", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 10f)
    }, new[]
    {
        ResourceType.Wood
    }, 14f)
    {
        GatherTimeFactor = 2f,
        OutputBuffer = 20f
    };
    // The Oil Well family: Oil Well, Oil Rig, Deep Well.
    private static readonly BuildingDef OilWell = new("Oil Well", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Iron, 25f),
        new(ResourceType.Stone, 20f),
        new(ResourceType.Wood, 10f)
    }, new[]
    {
        ResourceType.CrudeOil
    }, 8f)
    {
        Tier = 2,
        OutputBuffer = 20f
    };

    private static readonly BuildingDef OilRig = new("Oil Rig", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Iron, 25f),
        new(ResourceType.Stone, 20f),
        new(ResourceType.Wood, 10f),
        new(ResourceType.Steel, 30f)
    }, new[]
    {
        ResourceType.CrudeOil
    }, 8f)
    {
        Tier = 2,
        Speed = 1.75f,
        OutputBuffer = 20f,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 10f
        }
    };
    // The Smelter family: Smelter, Steel Mill, Electric Smelter.
    private static readonly BuildingDef Smelter = new("Smelter", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Stone, 40f),
        new(ResourceType.Wood, 15f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        BurnsFuel = true
    };
    private static readonly BuildingDef Refinery = new("Refinery", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Iron, 40f),
        new(ResourceType.Stone, 30f),
        new(ResourceType.Wood, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 20f,
            [CapacityType.Water] = 2f
        }
    };
    private static readonly BuildingDef Glassworks = new("Glassworks", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Stone, 40f),
        new(ResourceType.Wood, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        BurnsFuel = true
    };

    private static readonly BuildingDef Hq = new("HQ", 10, 16, Array.Empty<ResourceAmount>(), Array.Empty<ResourceType>(), 0f)
    {
        Storage = StorageRole.Hq,
        CargoPool = 150f,
        Permanent = true,
        Buildable = false,
        Network = NetworkRole.Anchor,
        CoverageRadius = 80f,
        HubReach = 180f,
        HubSlots = 4,
        PadOffset = 6.6f
    };
    // Where a ship lands and launches on a planet with no Shipyard; it holds one ship. No power, no water, no network role.
    private static readonly BuildingDef LandingPad = new("Landing Pad", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Stone, 40f),
        new(ResourceType.Iron, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 1
    };
    private static readonly BuildingDef Outpost = new("Outpost", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Steel, 60f),
        new(ResourceType.Iron, 60f),
        new(ResourceType.Stone, 80f),
        new(ResourceType.Glass, 40f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Network = NetworkRole.Anchor,
        CoverageRadius = 40f,
        HubReach = 150f,
        HubSlots = 3,
        PadOffset = 2.6f
    };
    private static readonly BuildingDef Silo = new("Silo", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 30f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Storage = StorageRole.Silo
    };
    private static readonly BuildingDef Stockyard = new("Stockyard", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 40f),
        new(ResourceType.Iron, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Storage = StorageRole.ClassStore,
        StoresClass = StorageClass.Bulk
    };
    private static readonly BuildingDef TankFarm = new("Tank Farm", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Iron, 30f),
        new(ResourceType.Stone, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Storage = StorageRole.ClassStore,
        StoresClass = StorageClass.Fluid
    };
    private static readonly BuildingDef Warehouse = new("Warehouse", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 40f),
        new(ResourceType.Stone, 30f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Storage = StorageRole.Warehouse,
        CargoPool = 200f
    };
    private static readonly BuildingDef Vault = new("Vault", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Steel, 40f),
        new(ResourceType.Stone, 40f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Storage = StorageRole.ClassStore,
        StoresClass = StorageClass.Secure
    };

    private static readonly BuildingDef SmallHub = new("Small Hub", 4, 4, new ResourceAmount[]
    {
        new(ResourceType.Stone, 60f),
        new(ResourceType.Lumber, 40f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Network = NetworkRole.Hub,
        CoverageRadius = 32f
    };
    private static readonly BuildingDef MediumHub = new("Medium Hub", 4, 4, new ResourceAmount[]
    {
        new(ResourceType.Stone, 100f),
        new(ResourceType.Lumber, 65f),
        new(ResourceType.Steel, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 3,
        Network = NetworkRole.Hub,
        CoverageRadius = 44f
    };
    private static readonly BuildingDef LargeHub = new("Large Hub", 4, 4, new ResourceAmount[]
    {
        new(ResourceType.Stone, 150f),
        new(ResourceType.Lumber, 95f),
        new(ResourceType.Steel, 30f),
        new(ResourceType.Copper, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 4,
        Network = NetworkRole.Hub,
        CoverageRadius = 56f
    };
    private static readonly BuildingDef Relay = new("Relay", 4, 4, new ResourceAmount[]
    {
        new(ResourceType.Wood, 5f),
        new(ResourceType.Stone, 10f),
        new(ResourceType.Iron, 5f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Network = NetworkRole.Relay,
        CoverageRadius = 4.5f,
        LinkRadius = 180f
    };

    private static readonly BuildingDef WaterWheel = new("Water Wheel", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 40f),
        new(ResourceType.Stone, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Supplies = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 10f
        },
        Placement = Placement.FacingRiver
    };
    private static readonly BuildingDef BurnerGenerator = new("Burner Generator", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Stone, 60f),
        new(ResourceType.Iron, 40f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Supplies = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 35f
        },
        BurnsFuel = true
    };
    private static readonly BuildingDef LumberMill = new("Lumber Mill", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 30f),
        new(ResourceType.Iron, 20f)
    }, new[]
    {
        ResourceType.Wood
    }, 18f)
    {
        GatherTimeFactor = 2f,
        Tier = 2,
        Speed = 1.75f,
        OutputBuffer = 40f,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 5f
        }
    };

    private static readonly BuildingDef AdvancedLumberMill = new("Advanced Lumber Mill", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 40f),
        new(ResourceType.Iron, 20f),
        new(ResourceType.Steel, 30f)
    }, new[]
    {
        ResourceType.Wood
    }, 18f)
    {
        GatherTimeFactor = 2f,
        Tier = 3,
        Speed = 2.15f,
        OutputBuffer = 40f,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 10f
        }
    };
    private static readonly BuildingDef DrillRig = new("Drill Rig", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 25f),
        new(ResourceType.Stone, 20f),
        new(ResourceType.Iron, 30f)
    }, new[]
    {
        ResourceType.IronOre,
        ResourceType.CopperOre,
        ResourceType.Coal,
        ResourceType.Stone,
        ResourceType.Bauxite,
        ResourceType.Quartz,
        ResourceType.Limestone,
        ResourceType.Sulfur,
        ResourceType.TitaniumOre,
        ResourceType.RareEarths,
        ResourceType.UraniumOre,
        ResourceType.Crystals
    }, 18f)
    {
        GatherTimeFactor = 2f,
        Tier = 2,
        Speed = 1.75f,
        OutputBuffer = 40f,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 10f
        }
    };

    // The Water Pump family: Water Pump, Pumping Station, Advanced Pumping Station.
    private static readonly BuildingDef WaterPump = new("Water Pump", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 20f),
        new(ResourceType.Stone, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Supplies = new Dictionary<CapacityType, float>
        {
            [CapacityType.Water] = 4f
        },
        Placement = Placement.FacingWater
    };
    private static readonly BuildingDef PumpingStation = new("Pumping Station", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 20f),
        new(ResourceType.Stone, 20f),
        new(ResourceType.Iron, 30f),
        new(ResourceType.Steel, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Supplies = new Dictionary<CapacityType, float>
        {
            [CapacityType.Water] = 10f
        },
        Placement = Placement.FacingWater,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 5f
        }
    };

    private static readonly BuildingDef AdvancedPumpingStation = new("Advanced Pumping Station", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 20f),
        new(ResourceType.Stone, 20f),
        new(ResourceType.Iron, 30f),
        new(ResourceType.Steel, 40f),
        new(ResourceType.Concrete, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 3,
        Supplies = new Dictionary<CapacityType, float>
        {
            [CapacityType.Water] = 16f
        },
        Placement = Placement.FacingWater,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 10f
        }
    };
    // The Sand Collector family: Sand Collector, Sand Sifter, Sand Dredge.
    // Collectors without a field: each gathers Sand from the desert ground it stands on.
    private static readonly BuildingDef SandCollector = new("Sand Collector", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Lumber, 20f),
        new(ResourceType.Stone, 10f),
        new(ResourceType.Concrete, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Placement = Placement.OnSand,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 5f
        },
        ProduceSeconds = 16f,
        OutputBuffer = 40f
    };

    private static readonly BuildingDef SandSifter = new("Sand Sifter", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Lumber, 20f),
        new(ResourceType.Stone, 10f),
        new(ResourceType.Iron, 20f),
        new(ResourceType.Steel, 10f),
        new(ResourceType.Concrete, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Placement = Placement.OnSand,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 10f
        },
        ProduceSeconds = 12f,
        OutputBuffer = 40f
    };
    private static readonly BuildingDef SandDredge = new("Sand Dredge", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Lumber, 20f),
        new(ResourceType.Stone, 10f),
        new(ResourceType.Iron, 20f),
        new(ResourceType.Steel, 40f),
        new(ResourceType.Concrete, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 3,
        Placement = Placement.OnSand,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 15f
        },
        ProduceSeconds = 8f,
        OutputBuffer = 40f
    };

    private static readonly BuildingDef Depot = new("Depot", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 40f),
        new(ResourceType.Stone, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        TruckSlots = 4
    };

    private static readonly BuildingDef Forester = new("Forester", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 30f),
        new(ResourceType.Stone, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Placement = Placement.OpenGrassCell,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Water] = 4f
        },
        Plot = (150f, 180f, 30f)
    };
    private static readonly BuildingDef Quarry = new("Quarry", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Iron, 40f),
        new(ResourceType.Wood, 30f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Placement = Placement.BesideMountain,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 10f
        },
        ProduceSeconds = 6f,
        OutputBuffer = 40f
    };
    // The Kiln family: Charcoal Kiln, Cement Kiln, Tile Kiln.
    private static readonly BuildingDef CharcoalKiln = new("Charcoal Kiln", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Stone, 30f),
        new(ResourceType.Wood, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
    };
    private static readonly BuildingDef RockCrusher = new("Rock Crusher", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Iron, 30f),
        new(ResourceType.Stone, 20f),
        new(ResourceType.Lumber, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 1,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 5f
        }
    };
    private static readonly BuildingDef DeepWell = new("Deep Well", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Iron, 25f),
        new(ResourceType.Stone, 20f),
        new(ResourceType.Wood, 10f),
        new(ResourceType.Steel, 50f),
        new(ResourceType.Concrete, 30f)
    }, new[]
    {
        ResourceType.CrudeOil
    }, 8f)
    {
        Tier = 3,
        Speed = 2.15f,
        DeepSites = new[]
        {
            ResourceType.CrudeOil
        },
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 15f
        },
        ProduceSeconds = 80f / 3f,
        OutputBuffer = 20f
    };
    private static readonly BuildingDef DeepMine = new("Deep Mine", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 25f),
        new(ResourceType.Stone, 20f),
        new(ResourceType.Iron, 30f),
        new(ResourceType.Steel, 60f),
        new(ResourceType.Concrete, 30f)
    }, new[]
    {
        ResourceType.IronOre,
        ResourceType.CopperOre,
        ResourceType.Coal,
        ResourceType.Stone,
        ResourceType.Bauxite,
        ResourceType.Quartz,
        ResourceType.Limestone,
        ResourceType.Sulfur,
        ResourceType.TitaniumOre,
        ResourceType.RareEarths,
        ResourceType.UraniumOre,
        ResourceType.Crystals
    }, 18f)
    {
        GatherTimeFactor = 2f,
        Tier = 3,
        Speed = 2.15f,
        DeepSites = new[]
        {
            ResourceType.IronOre,
            ResourceType.CopperOre,
            ResourceType.Bauxite,
            ResourceType.TitaniumOre,
            ResourceType.Quartz,
            ResourceType.Limestone
        },
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 20f
        },
        ProduceSeconds = 20f,
        OutputBuffer = 40f
    };

    private static readonly BuildingDef SteelMill = new("Steel Mill", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Stone, 60f),
        new(ResourceType.Wood, 15f),
        new(ResourceType.Iron, 40f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 15f
        }
    };
    private static readonly BuildingDef Electrolyzer = new("Electrolyzer", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Iron, 40f),
        new(ResourceType.Copper, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 25f,
            [CapacityType.Water] = 6f
        }
    };
    private static readonly BuildingDef FuelPlant = new("Fuel Plant", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Steel, 40f),
        new(ResourceType.Copper, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 10f
        }
    };
    private static readonly BuildingDef ChemicalPlant = new("Chemical Plant", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Steel, 40f),
        new(ResourceType.Copper, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 15f,
            [CapacityType.Water] = 2f
        }
    };
    private static readonly BuildingDef ElectricSmelter = new("Electric Smelter", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Stone, 60f),
        new(ResourceType.Wood, 15f),
        new(ResourceType.Iron, 40f),
        new(ResourceType.Steel, 50f),
        new(ResourceType.Copper, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 30f
        }
    };

    private static readonly BuildingDef Fabricator = new("Fabricator", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Steel, 40f),
        new(ResourceType.Copper, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 3,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 20f
        }
    };
    private static readonly BuildingDef ElectronicsWorks = new("Electronics Works", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Steel, 30f),
        new(ResourceType.Copper, 30f),
        new(ResourceType.Glass, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 3,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 15f,
            [CapacityType.Water] = 2f
        }
    };
    private static readonly BuildingDef TileKiln = new("Tile Kiln", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Stone, 40f),
        new(ResourceType.Wood, 10f),
        new(ResourceType.Iron, 20f),
        new(ResourceType.Lumber, 20f),
        new(ResourceType.Steel, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 3,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 20f
        }
    };
    private static readonly BuildingDef AssemblyPlant = new("Assembly Plant", 10, 10, new ResourceAmount[]
    {
        new(ResourceType.SteelBeam, 20f),
        new(ResourceType.HullPlate, 20f),
        new(ResourceType.Circuit, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 4,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 30f
        }
    };
    private static readonly BuildingDef Shipyard = new("Shipyard", 12, 20, new ResourceAmount[]
    {
        new(ResourceType.SteelBeam, 40f),
        new(ResourceType.HullPlate, 20f),
        new(ResourceType.Circuit, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 4,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 45f
        }
    };
    // Sends cargo (or its planet's Station Core) up to the planet's station (SimulationLauncher).
    private static readonly BuildingDef CargoLauncher = new("Cargo Launcher", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.SteelBeam, 20f),
        new(ResourceType.HullPlate, 10f),
        new(ResourceType.Circuit, 5f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 4,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 25f
        }
    };

    private static readonly BuildingDef Sawmill = new("Sawmill", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Wood, 30f),
        new(ResourceType.Stone, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
    };
    private static readonly BuildingDef CementKiln = new("Cement Kiln", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Stone, 40f),
        new(ResourceType.Wood, 10f),
        new(ResourceType.Iron, 20f),
        new(ResourceType.Lumber, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        BurnsFuel = true
    };
    private static readonly BuildingDef ConcreteMixer = new("Concrete Mixer", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Iron, 30f),
        new(ResourceType.Lumber, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 5f,
            [CapacityType.Water] = 1f
        }
    };
    private static readonly BuildingDef BrineWell = new("Brine Well", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Steel, 30f),
        new(ResourceType.Concrete, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 2,
        Placement = Placement.OnSaltFlat,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 15f,
            [CapacityType.Water] = 1f
        }
    };
    private static readonly BuildingDef SemiconductorFab = new("Semiconductor Fab", 10, 10, new ResourceAmount[]
    {
        new(ResourceType.Steel, 40f),
        new(ResourceType.Concrete, 30f),
        new(ResourceType.Glass, 20f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 3,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 25f,
            [CapacityType.Water] = 4f
        }
    };
    private static readonly BuildingDef EnrichmentPlant = new("Enrichment Plant", 10, 10, new ResourceAmount[]
    {
        new(ResourceType.Concrete, 40f),
        new(ResourceType.ArmorPlate, 20f),
        new(ResourceType.ElectricMotor, 10f),
        new(ResourceType.Computer, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 4,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 60f,
            [CapacityType.Water] = 10f
        }
    };

    private static readonly BuildingDef SolarArray = new("Solar Array", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.SolarCell, 20f),
        new(ResourceType.AluminumFrame, 10f),
        new(ResourceType.Concrete, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 3,
        Solar = true,
        Supplies = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 50f
        }
    };
    private static readonly BuildingDef BatteryBank = new("Battery Bank", 6, 6, new ResourceAmount[]
    {
        new(ResourceType.Battery, 20f),
        new(ResourceType.Steel, 20f),
        new(ResourceType.Concrete, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 3,
        StoreCapacity = 9000f,
        StoreRate = 50f
    };
    private static readonly BuildingDef FissionReactor = new("Fission Reactor", 10, 10, new ResourceAmount[]
    {
        new(ResourceType.Concrete, 40f),
        new(ResourceType.ArmorPlate, 20f),
        new(ResourceType.HeatShield, 10f),
        new(ResourceType.SensorArray, 6f),
        new(ResourceType.Computer, 10f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Tier = 4,
        BurnsFuel = true,
        Fuels = new[]
        {
            ResourceType.FuelRod
        },
        Supplies = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 400f
        },
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Water] = 30f
        }
    };

    private static readonly BuildingDef ResearchLab = new("Research Lab", 8, 8, new ResourceAmount[]
    {
        new(ResourceType.Stone, 40f),
        new(ResourceType.Wood, 30f),
        new(ResourceType.Iron, 30f)
    }, Array.Empty<ResourceType>(), 0f)
    {
        Researches = true,
        Draws = new Dictionary<CapacityType, float>
        {
            [CapacityType.Power] = 10f
        }
    };

    /// <summary>
    /// What each buildable building makes or gives the player and what it needs, in a line for the
    /// build menu's tooltip.
    /// </summary>
    private static readonly Dictionary<BuildingType, string> Descriptions = new()
    {
        [BuildingType.Mine] = "Digs Iron Ore, Copper Ore, Coal, Stone, and other ore deposits nearby.",
        [BuildingType.LumberCamp] = "Cuts Wood from nearby forests.",
        [BuildingType.Smelter] = "Smelts Iron Ore or Copper Ore into Iron or Copper; burns fuel.",
        [BuildingType.Refinery] = "Refines Crude Oil into Kerosene; needs Power and Water.",
        [BuildingType.OilWell] = "Pumps Crude Oil; build it right beside an oil seep.",
        [BuildingType.Silo] = "Raises the storage limit of one chosen Bulk resource, such as Wood.",
        [BuildingType.Stockyard] = "Raises the Wood, Stone, ore, and other Bulk storage limits.",
        [BuildingType.TankFarm] = "Raises the Crude Oil, Kerosene, and other Fluid storage limits.",
        [BuildingType.Warehouse] = "Adds Cargo space for Iron, Steel, parts, and other goods.",
        [BuildingType.Vault] = "Raises the Rare Earths, Uranium Ore, and other Secure storage limits.",
        [BuildingType.SmallHub] = "Extends the HQ's or an Outpost's network to buildings nearby.",
        [BuildingType.Relay] = "Links Outposts back to the HQ over a long distance.",
        [BuildingType.Outpost] = "A remote base for hubs, linked home by Relays; trucks unload at its pad.",
        [BuildingType.LandingPad] = "Your ship lands here and launches from here; holds one ship.",
        [BuildingType.WaterWheel] = "Makes Power with no fuel; build it facing a river.",
        [BuildingType.BurnerGenerator] = "Makes lots of Power by burning Coal, Charcoal, or Wood.",
        [BuildingType.WaterPump] = "Supplies a little Water; build it facing water.",
        [BuildingType.SandPit] = "Digs Sand from a Sand field.",
        [BuildingType.SandCollector] = "Slowly gathers Sand from desert ground; needs Power.",
        [BuildingType.Glassworks] = "Makes Glass from Sand; burns fuel.",
        [BuildingType.Depot] = "Its trucks haul resources from collectors back to the HQ or an Outpost.",
        [BuildingType.Forester] = "Plants a Wood field that regrows on open grass; needs Water.",
        [BuildingType.Quarry] = "Cuts Stone (or Limestone) beside a mountain; needs Power.",
        [BuildingType.Kiln] = "Turns Wood into Charcoal for fuel and steelmaking.",
        [BuildingType.RockCrusher] = "Crushes Stone into Sand; needs Power.",
        [BuildingType.Electrolyzer] = "Makes Hydrogen or Liquid Oxygen from Water; needs Power.",
        [BuildingType.FuelPlant] = "Makes Rocket Fuel from Kerosene and Hydrogen; needs Power.",
        [BuildingType.ChemicalPlant] = "Makes Plastic, Rubber, and more from Crude Oil and Sulfur; needs Power.",
        [BuildingType.Fabricator] = "Makes parts such as Hull Plate and Steel Beam from metals; needs Power.",
        [BuildingType.ElectronicsWorks] = "Makes Copper Wire and Circuits from Copper and Plastic; needs Power.",
        [BuildingType.AssemblyPlant] = "Assembles advanced parts such as Control Module and Fuel Tank.",
        [BuildingType.Shipyard] = "Builds Hull Sections, Engines, and Station Cores, and launches your ship.",
        [BuildingType.CargoLauncher] = "Launches cargo up to this planet's station, or its Station Core to make one.",
        [BuildingType.Sawmill] = "Saws Wood into Lumber.",
        [BuildingType.ConcreteMixer] = "Mixes Cement and Sand into Concrete; needs Power and Water.",
        [BuildingType.BrineWell] = "Draws Lithium from desert salt flats; needs Power and Water.",
        [BuildingType.SemiconductorFab] = "Makes Silicon Wafers, Processors, and Solar Cells; needs Power.",
        [BuildingType.EnrichmentPlant] = "Turns Uranium Ore into Enriched Uranium and Fuel Rods; needs Power.",
        [BuildingType.SolarArray] = "Makes Power from sunlight, none at night; no fuel.",
        [BuildingType.BatteryBank] = "Stores spare Power and gives it back during shortages.",
        [BuildingType.FissionReactor] = "Makes huge Power by burning Fuel Rods; needs Water to cool.",
        [BuildingType.ResearchLab] = "Speeds up research; each extra lab adds more. Needs Power."
    };

    /// <summary>The descriptions of the leveled families' higher levels (level 1's is in <see cref="Descriptions"/>).</summary>
    private static readonly Dictionary<(BuildingType Type, int Level), string> LevelDescriptions = new()
    {
        [(BuildingType.Mine, 2)] = "Powered Mine: digs ores plus Rare Earths, Uranium Ore, Crystals.",
        [(BuildingType.Mine, 3)] = "Mines on past worked-out ore and motherlodes beside it; needs Power.",
        [(BuildingType.LumberCamp, 2)] = "A faster, powered Lumber Camp: cuts nearby Wood; needs Power.",
        [(BuildingType.LumberCamp, 3)] = "The fastest Lumber Camp: cuts nearby Wood; needs Power.",
        [(BuildingType.WaterPump, 2)] = "Supplies more Water facing water; needs Power.",
        [(BuildingType.WaterPump, 3)] = "Supplies four Pumps' worth of Water facing water; needs Power.",
        [(BuildingType.SandCollector, 2)] = "Gathers Sand faster than a Collector; needs Power.",
        [(BuildingType.SandCollector, 3)] = "Gathers Sand twice as fast as a Collector; needs Power.",
        [(BuildingType.OilWell, 2)] = "A faster, powered Oil Well: pumps Crude Oil from a seep.",
        [(BuildingType.OilWell, 3)] = "Pumps on past worked-out oil and Salt Domes beside it; needs Power.",
        [(BuildingType.Smelter, 2)] = "Smelts Iron and Copper, and makes Steel; runs on Power.",
        [(BuildingType.Smelter, 3)] = "Adds Aluminum, Silicon, and Titanium; needs lots of Power.",
        [(BuildingType.Kiln, 2)] = "Adds Cement from Limestone; burns fuel.",
        [(BuildingType.Kiln, 3)] = "Adds Ceramic Tile from Silicon and Aluminum; runs on Power.",
        [(BuildingType.SmallHub, 2)] = "Extends the network to buildings further around it.",
        [(BuildingType.SmallHub, 3)] = "Extends the network furthest around it."
    };

    /// <summary>A building's one-line description at a level, or "" for one that cannot be built (the HQ).</summary>
    public static string DescriptionOf(BuildingType type, int level = 1)
    {
        return level > 1 ? LevelDescriptions.GetValueOrDefault((type, level), "") : Descriptions.GetValueOrDefault(type, "");
    }

    /// <summary>The leveled families' definitions by level, level 1 first.</summary>
    private static readonly Dictionary<BuildingType, BuildingDef[]> LevelTable = new()
    {
        [BuildingType.Mine] = new[] { Mine, DrillRig, DeepMine },
        [BuildingType.LumberCamp] = new[] { LumberCamp, LumberMill, AdvancedLumberMill },
        [BuildingType.WaterPump] = new[] { WaterPump, PumpingStation, AdvancedPumpingStation },
        [BuildingType.SandCollector] = new[] { SandCollector, SandSifter, SandDredge },
        [BuildingType.OilWell] = new[] { OilWell, OilRig, DeepWell },
        [BuildingType.Smelter] = new[] { Smelter, SteelMill, ElectricSmelter },
        [BuildingType.Kiln] = new[] { CharcoalKiln, CementKiln, TileKiln },
        [BuildingType.SmallHub] = new[] { SmallHub, MediumHub, LargeHub }
    };

    /// <summary>How many levels a type has: 3 for a leveled family, 1 for every other building.</summary>
    public static int Levels(BuildingType type)
    {
        return LevelTable.TryGetValue(type, out BuildingDef[]? levels) ? levels.Length : 1;
    }

    /// <summary>A type's definition at a level (1 to <see cref="Levels"/>); level 1 is <see cref="For(BuildingType)"/>.</summary>
    public static BuildingDef For(BuildingType type, int level)
    {
        if (level < 1 || level > Levels(type))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, $"{type} has levels 1 to {Levels(type)}");
        }
        return LevelTable.TryGetValue(type, out BuildingDef[]? levels) ? levels[level - 1] : For(type);
    }

    /// <summary>Every buildable type and level, level by level within a type, in enum order.</summary>
    public static IEnumerable<(BuildingType Type, int Level)> AllLevels()
    {
        foreach (BuildingType type in Enum.GetValues<BuildingType>())
        {
            for (int level = 1; level <= Levels(type); level++)
            {
                yield return (type, level);
            }
        }
    }

    public static BuildingDef For(BuildingType type)
    {
        return type switch
        {
            BuildingType.Mine => Mine,
            BuildingType.SandPit => SandPit,
            BuildingType.LumberCamp => LumberCamp,
            BuildingType.Smelter => Smelter,
            BuildingType.Refinery => Refinery,
            BuildingType.OilWell => OilWell,
            BuildingType.Hq => Hq,
            BuildingType.Silo => Silo,
            BuildingType.Stockyard => Stockyard,
            BuildingType.TankFarm => TankFarm,
            BuildingType.Warehouse => Warehouse,
            BuildingType.Vault => Vault,
            BuildingType.SmallHub => SmallHub,
            BuildingType.Relay => Relay,
            BuildingType.WaterWheel => WaterWheel,
            BuildingType.BurnerGenerator => BurnerGenerator,
            BuildingType.WaterPump => WaterPump,
            BuildingType.SandCollector => SandCollector,
            BuildingType.Glassworks => Glassworks,
            BuildingType.Depot => Depot,
            BuildingType.Forester => Forester,
            BuildingType.Quarry => Quarry,
            BuildingType.Kiln => CharcoalKiln,
            BuildingType.RockCrusher => RockCrusher,
            BuildingType.Electrolyzer => Electrolyzer,
            BuildingType.FuelPlant => FuelPlant,
            BuildingType.ChemicalPlant => ChemicalPlant,
            BuildingType.Fabricator => Fabricator,
            BuildingType.ElectronicsWorks => ElectronicsWorks,
            BuildingType.AssemblyPlant => AssemblyPlant,
            BuildingType.Shipyard => Shipyard,
            BuildingType.Sawmill => Sawmill,
            BuildingType.ConcreteMixer => ConcreteMixer,
            BuildingType.BrineWell => BrineWell,
            BuildingType.SemiconductorFab => SemiconductorFab,
            BuildingType.EnrichmentPlant => EnrichmentPlant,
            BuildingType.SolarArray => SolarArray,
            BuildingType.BatteryBank => BatteryBank,
            BuildingType.FissionReactor => FissionReactor,
            BuildingType.ResearchLab => ResearchLab,
            BuildingType.Outpost => Outpost,
            BuildingType.LandingPad => LandingPad,
            BuildingType.CargoLauncher => CargoLauncher,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "no building definition")
        };
    }
}
