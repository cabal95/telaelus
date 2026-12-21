using System.Collections.Generic;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

// The sim's whole state as plain data for a save (see Simulation.Save and Simulation.Load, and
// SaveFormat for the file). Everything derived each tick (who is online, the occupied cells,
// discovery events) is rebuilt on load and not stored.

public sealed class SaveData
{
    public WorldData World { get; set; } = new();
    public List<ChunkData> Chunks { get; set; } = new();
    public List<FieldData> Fields { get; set; } = new();
    public List<WorkedOutData> WorkedOut { get; set; } = new();
    public List<BuildingData> Buildings { get; set; } = new();
    public List<TruckData> Trucks { get; set; } = new();
    /// <summary>Collector and truck ids a truck found no path for.</summary>
    public List<int[]> Unreachable { get; set; } = new();
    public List<AmountData> Stockpile { get; set; } = new();
    public List<ResourceType> Discovered { get; set; } = new();
    public int ShipsLaunched { get; set; }
    /// <summary>Ships landed here, ready to relaunch (absent in older saves: 0).</summary>
    public int ShipsLanded { get; set; }

    /// <summary>The Landing Pads a ship stands on, by building id (absent: none).</summary>
    public List<int>? ShipPads { get; set; }

    /// <summary>Whether the base came from the outpost kit (absent in older saves: Home).</summary>
    public bool Outpost { get; set; }

    /// <summary>Whether the planet is being scouted: landed on, with no base yet (older saves: false).</summary>
    public bool Scouting { get; set; }
    public float TimeOfDay { get; set; }
    public ResearchData Research { get; set; } = new();
    /// <summary>The paved road cells, each [x, z], by row.</summary>
    public List<int[]> RoadCells { get; set; } = new();

    /// <summary>An older save's 2 x 2 road tiles (corner cells), read only; each loads as its four cells.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<int[]>? RoadTiles { get; set; }
    public List<BridgeData> Bridges { get; set; } = new();
    public float[] Player { get; set; } = new float[3];
    /// <summary>The map cell sight was last revealed from (it reveals again only on entering another), or null.</summary>
    public int[]? RevealedFrom { get; set; }
    public int NextBuildingId { get; set; }
    public int NextFieldId { get; set; }
    public int NextTruckId { get; set; }
    public int NextBridgeId { get; set; }
    /// <summary>Last tick's capacity readings (a Fission Reactor reads last tick's Water).</summary>
    public List<CapacityData> Capacity { get; set; } = new();
}

public sealed class WorldData
{
    public WorldKind Kind { get; set; }
    public int Seed { get; set; }
    public string? Planet { get; set; }

    /// <summary>The planet's day in seconds (absent in older saves: the starter planet's 600).</summary>
    public float DaySeconds { get; set; } = Simulation.DayLength;
    public bool Fog { get; set; }
}

/// <summary>A chunk's layers, one byte per map cell (x major): terrain, biome, feature, river flow (255 for none), explored.</summary>
public sealed class ChunkData
{
    public int X { get; set; }
    public int Z { get; set; }
    public byte[] Terrain { get; set; } = System.Array.Empty<byte>();
    public byte[] Biomes { get; set; } = System.Array.Empty<byte>();
    public byte[] Features { get; set; } = System.Array.Empty<byte>();
    public byte[] Flows { get; set; } = System.Array.Empty<byte>();
    public byte[] Explored { get; set; } = System.Array.Empty<byte>();
}

public sealed class FieldData
{
    public int Id { get; set; }
    public ResourceType Type { get; set; }
    public MotherlodeType? Motherlode { get; set; }
    public int MapX { get; set; }
    public int MapZ { get; set; }
    public float InitialAmount { get; set; }
    public float Amount { get; set; }
    public int? Owner { get; set; }
    public bool Growing { get; set; }
    public float GrowLeft { get; set; }
}

public sealed class WorkedOutData
{
    public int MapX { get; set; }
    public int MapZ { get; set; }
    public ResourceType Deposit { get; set; }
}

public sealed class AmountData
{
    public ResourceType Type { get; set; }
    public float Amount { get; set; }

    public AmountData()
    {
    }

    public AmountData(ResourceType type, float amount)
    {
        Type = type;
        Amount = amount;
    }
}

public sealed class BuildingData
{
    public int Id { get; set; }
    public BuildingType Type { get; set; }
    public int AnchorX { get; set; }
    public int AnchorZ { get; set; }
    public Facing Facing { get; set; }

    /// <summary>Its footprint width when saved (east-west, after facing); 0 in a save from before this was kept.</summary>
    public int Width { get; set; }

    /// <summary>Its level (1 for a building that has one).</summary>
    public int Level { get; set; } = 1;

    /// <summary>Everything it has cost (its level's cost and each upgrade's price), for its refund.</summary>
    public List<AmountData> Paid { get; set; } = new();

    public bool Enabled { get; set; }

    /// <summary>Seconds left to build it or its upgrade; 0 (built) in a save from before construction.</summary>
    public float BuildLeft { get; set; }

    /// <summary>The level an upgrade under construction goes back to if cancelled; 0 for none.</summary>
    public int UpgradingFrom { get; set; }

    public int RecipeIndex { get; set; }
    public int? PendingRecipe { get; set; }
    /// <summary>Each input choice as [recipe, input, type]; an older save's [input, type] is for its RecipeIndex.</summary>
    public List<int[]> InputChoices { get; set; } = new();
    /// <summary>The crafting queue as [recipe, remaining] in order; absent in older saves (an empty queue).</summary>
    public List<int[]> Queue { get; set; } = new();

    /// <summary>A queueing processor's hold as [recipe, target], or null (Queue mode; older saves).</summary>
    public int[]? Hold { get; set; }
    public List<AmountData> CycleInputs { get; set; } = new();
    public List<AmountData> Output { get; set; } = new();
    /// <summary>Only in older saves: an input buffer, moved to storage on load.</summary>
    public List<AmountData> Input { get; set; } = new();
    /// <summary>Only in older saves: a fuel slot, moved to storage on load.</summary>
    public List<AmountData> FuelSlot { get; set; } = new();
    public ResourceType? Burning { get; set; }
    public float BurnLeft { get; set; }
    public float Charge { get; set; }
    public ResourceType? FuelChoice { get; set; }
    public ResourceType SiloResource { get; set; }
    /// <summary>A Cargo Launcher's manifest lines (absent: none).</summary>
    public List<AmountData>? Manifest { get; set; }
    /// <summary>What a Cargo Launcher has loaded (absent: nothing).</summary>
    public List<AmountData>? Payload { get; set; }
    public bool RepeatLaunch { get; set; }
    /// <summary>Only in older saves: an extractor's one worked field, its progress in Progress.</summary>
    public int? CurrentField { get; set; }
    /// <summary>An extractor's worked fields, one per type.</summary>
    public List<int> WorkedFields { get; set; } = new();
    /// <summary>An extractor's seconds toward the next unit of each worked type.</summary>
    public List<AmountData> FieldProgress { get; set; } = new();
    public bool Crafting { get; set; }
    public float Progress { get; set; }
    public ResourceType? OutputChoice { get; set; }
    public int? SiteMotherlode { get; set; }
    public ResourceType? SiteDeposit { get; set; }
    public int? Plot { get; set; }
    public float PlotWait { get; set; }
}

public sealed class TruckData
{
    public int Id { get; set; }
    public int Depot { get; set; }
    public int Bay { get; set; }
    public bool CameWithDepot { get; set; }
    public float[] Position { get; set; } = new float[3];
    public float[] Heading { get; set; } = new float[3];
    public TruckState State { get; set; }
    public ResourceType? Cargo { get; set; }
    public float Amount { get; set; }
    public int? Target { get; set; }
    /// <summary>The anchor it takes its load to; absent in saves from before Outposts (the HQ then).</summary>
    public int? DropOff { get; set; }
    public float Timer { get; set; }
    /// <summary>The cell centers it follows, x and z in pairs (y is always 0).</summary>
    public float[] Path { get; set; } = System.Array.Empty<float>();
    public int PathIndex { get; set; }
}

public sealed class ResearchData
{
    public ResearchProject? Active { get; set; }
    public List<ResearchProgressData> Projects { get; set; } = new();
}

public sealed class ResearchProgressData
{
    public ResearchProject Project { get; set; }
    public double Progress { get; set; }
    public bool Paid { get; set; }
    public bool Complete { get; set; }
}

public sealed class BridgeData
{
    public int Id { get; set; }
    public bool AlongX { get; set; }
    public List<int[]> Tiles { get; set; } = new();
}

public sealed class CapacityData
{
    /// <summary>The capacity type's name, kept as text so a save from before a type was removed (Sand) still loads.</summary>
    public string Type { get; set; } = "";
    public float Supply { get; set; }
    public float Demand { get; set; }
    public float Speed { get; set; }
    public CapacityState State { get; set; }
    public float Stored { get; set; }
    public float StoreCapacity { get; set; }
    public float StoreFlow { get; set; }
}
