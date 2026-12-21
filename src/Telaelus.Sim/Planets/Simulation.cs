using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Paths;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>
/// The authoritative game state and logic. Fixed-step, and free of Godot nodes
/// and input devices. In single-player this runs in-process; conceptually it is
/// the future authoritative "server".
///
/// The world has two grid levels. A fine cell is 1 x 1 world unit; buildings,
/// collision, and movement live on fine cells. A map cell is a square of
/// FineCellsPerMapCell x FineCellsPerMapCell fine cells; terrain and resource
/// fields live on map cells, which are stored in chunks (see SimulationWorld).
/// Coordinates are signed integers, and fine-to-map
/// conversion uses floor division so negative coordinates map correctly.
/// </summary>
public sealed partial class Simulation
{
    public const int FineCellsPerMapCell = 4;

    /// <summary>A bounded world's size in map cells; a generated world has none and throws.</summary>
    public int MapWidth => World.IsBounded ? World.BoundedSize : throw new InvalidOperationException("a generated world has no width");
    public int MapHeight => World.IsBounded ? World.BoundedSize : throw new InvalidOperationException("a generated world has no height");

    /// <summary>A bounded world's size in fine cells; it occupies [0, GridWidth) on X.</summary>
    public int GridWidth => MapWidth * FineCellsPerMapCell;
    public int GridHeight => MapHeight * FineCellsPerMapCell;

    public Player Player { get; } = new();

    /// <summary>Input for the current tick, set by the presentation before Step.</summary>
    public PlayerIntent Intent;

    private readonly List<ResourceField> _fields = new();
    private readonly Dictionary<(int MapX, int MapZ), ResourceField> _fieldsByMapCell = new();
    public IReadOnlyList<ResourceField> Fields => _fields;

    private readonly List<Building> _buildings = new();
    public IReadOnlyList<Building> Buildings => _buildings;

    private readonly HashSet<(int X, int Z)> _occupied = new();

    private readonly Dictionary<ResourceType, float> _stockpile = new();
    public IReadOnlyDictionary<ResourceType, float> Stockpile => _stockpile;

    /// <summary>The field currently in range to hand-harvest, or null.</summary>
    public ResourceField? HarvestTarget { get; private set; }

    /// <summary>Progress toward the next hand-gathered unit, 0 to 1; drops to 0 on release or a target change.</summary>
    public float HarvestProgress { get; private set; }

    /// <summary>Whether the harvest target's resource has no room in storage, so harvesting it does nothing.</summary>
    public bool HarvestBlocked => HarvestTarget is ResourceField target && !HasRoom(target.Type, Mathf.Min(target.Amount, 1f));

    /// <summary>How many ships have been launched (the bot goal "launch" is the first).</summary>
    public int ShipsLaunched { get; private set; }

    /// <summary>Ships that landed here and stand ready to relaunch for their fuel.</summary>
    public int ShipsLanded { get; private set; }

    /// <summary>Seconds in the starter planet's day and night; a planet's own is <see cref="DaySeconds"/>.</summary>
    public const float DayLength = 600f;

    /// <summary>Seconds in this planet's day and night (its def's; larger planets turn more slowly).</summary>
    public float DaySeconds => Planet.DaySeconds;

    /// <summary>The time of day a new world starts at: mid-morning.</summary>
    public const float StartTimeOfDay = 0.3f;

    /// <summary>The time of day, 0 to 1 over <see cref="DaySeconds"/> (0 midnight, 0.5 midday).</summary>
    public float TimeOfDay { get; private set; } = StartTimeOfDay;

    /// <summary>The world's planet; the bounded test maps, which have none, use the starter planet's rules.</summary>
    public PlanetDef Planet => World.Planet ?? PlanetDefs.Starter;

    /// <summary>The daylight, 0 to 1, by the planet's day cycle.</summary>
    public float Daylight => Planet.Day.DaylightAt(TimeOfDay);

    private int _nextBuildingId;
    private int _nextFieldId;

    /// <summary>Bumped whenever a field is added, removed, or becomes workable, or work radii change; extractors look again.</summary>
    private int _fieldsVersion;

    private const float HarvestRange = 1.5f;

    /// <summary>The ship bill: what a launch takes from storage.</summary>
    public static readonly IReadOnlyList<ResourceAmount> LaunchCost = new ResourceAmount[]
    {
        new(ResourceType.HullSection, 4f),
        new(ResourceType.Engine, 1f),
        new(ResourceType.ControlModule, 1f),
        new(ResourceType.RocketFuel, 500f),
        new(ResourceType.LiquidOxygen, 200f)
    };

    /// <summary>What relaunching a landed ship takes from storage: the fuel part of the bill.</summary>
    public static readonly IReadOnlyList<ResourceAmount> RelaunchCost = new ResourceAmount[]
    {
        new(ResourceType.RocketFuel, 500f),
        new(ResourceType.LiquidOxygen, 200f)
    };

    /// <summary>A simulation of the fixed test map.</summary>
    public Simulation() : this(WorldSettings.TestMap)
    {
    }

    public Simulation(WorldSettings settings)
    {
        _walk = new WalkGraph(new WalkGround(this));
        Debug = new DebugTools(this);
        ResetWorld(settings);
    }

    public void Step(double dt)
    {
        RaiseAfterLoad();
        EnsureChunksAroundPlayer();
        WalkPlayer(dt);
        RevealAroundPlayer();
        UpdateInteraction();
        if (Intent.Harvest && InteractTarget is not null)
        {
            Interact(dt);
        }
        else if (Intent.Harvest && !Scouting)
        {
            Harvest(dt);
        }
        else
        {
            HarvestProgress = 0f;
            InteractProgress = 0f;
        }
        TimeOfDay = (TimeOfDay + (float)(dt / DaySeconds)) % 1f;
        StepBuildings(dt);
        StepTrucks(dt);
    }

    // ---- Grid -----------------------------------------------------------

    /// <summary>Whether a fine cell lies in the world: always in a generated world, inside the rectangle in a bounded one.</summary>
    public bool InBounds(int x, int z)
    {
        return !World.IsBounded || (x >= 0 && x < GridWidth && z >= 0 && z < GridHeight);
    }

    /// <summary>Whether a map cell lies in the world: always in a generated world, inside the rectangle in a bounded one.</summary>
    public bool MapInBounds(int mapX, int mapZ)
    {
        return !World.IsBounded || (mapX >= 0 && mapX < MapWidth && mapZ >= 0 && mapZ < MapHeight);
    }

    /// <summary>World-space center of a fine cell.</summary>
    public static Vector3 CellCenter(int x, int z)
    {
        return new Vector3(x + 0.5f, 0f, z + 0.5f);
    }

    /// <summary>The fine cell containing a world-space point.</summary>
    public static (int X, int Z) CellAt(float worldX, float worldZ)
    {
        return (Mathf.FloorToInt(worldX), Mathf.FloorToInt(worldZ));
    }

    /// <summary>The map-cell coordinate containing a fine-cell coordinate (floor division).</summary>
    public static int MapCellOf(int fine)
    {
        int quotient = fine / FineCellsPerMapCell;
        return fine % FineCellsPerMapCell < 0 ? quotient - 1 : quotient;
    }

    /// <summary>World-space center of a map cell.</summary>
    public static Vector3 MapCellCenter(int mapX, int mapZ)
    {
        float half = FineCellsPerMapCell * 0.5f;
        return new Vector3(mapX * FineCellsPerMapCell + half, 0f, mapZ * FineCellsPerMapCell + half);
    }

    // ---- Placement -------------------------------------------------------

    /// <summary>
    /// The standard placement rule: every footprint cell is in bounds, buildable
    /// (buildable terrain with no blocking feature), unoccupied, and not covered by a resource field, and no unit is inside the
    /// footprint (today, the player's cell). Extractors follow the same rule and
    /// may be placed with no field in range (they idle).
    /// </summary>
    public bool CanPlace(BuildingType type, int anchorX, int anchorZ, Facing facing)
    {
        BuildingDef def = BuildingDefs.For(type);
        // No building stands on a road or bridge: the paving must be removed first.
        (int footWidth, int footDepth) = def.Footprint(facing);
        for (int x = anchorX; x < anchorX + footWidth; x++)
        {
            for (int z = anchorZ; z < anchorZ + footDepth; z++)
            {
                if (IsPaved(x, z))
                {
                    return false;
                }
            }
        }
        if (CanPlaceRenewable(type, def, anchorX, anchorZ, facing) is bool special)
        {
            return special;
        }

        (int width, int depth) = def.Footprint(facing);
        for (int x = anchorX; x < anchorX + width; x++)
        {
            for (int z = anchorZ; z < anchorZ + depth; z++)
            {
                if (!InBounds(x, z) || !IsExplored(MapCellOf(x), MapCellOf(z)) || _occupied.Contains((x, z)) || !IsBuildable(x, z) || FieldAt(x, z) is not null)
                {
                    return false;
                }
                if (UnitOn(x, z))
                {
                    return false;
                }
                if (def.Placement == Placement.OnSand && TerrainAt(x, z) != TerrainType.Sand)
                {
                    return false;
                }
                if (def.Placement == Placement.OnSaltFlat && TerrainAt(x, z) != TerrainType.SaltFlat)
                {
                    return false;
                }
            }
        }
        return def.Placement switch
        {
            Placement.FacingWater => FacesWater(type, anchorX, anchorZ, facing),
            Placement.FacingRiver => FacesWater(type, anchorX, anchorZ, facing, riverOnly: true),
            _ => true
        };
    }

    /// <summary>
    /// Whether any of the fine cells just past a footprint's front edge (North is -Z, South +Z,
    /// East +X, West -X) is ShallowWater, DeepWater, or river channel (only river channel when
    /// <paramref name="riverOnly"/>).
    /// </summary>
    public bool FacesWater(BuildingType type, int anchorX, int anchorZ, Facing facing, bool riverOnly = false)
    {
        (int width, int depth) = BuildingDefs.For(type).Footprint(facing);
        foreach ((int x, int z) in FrontRow(anchorX, anchorZ, width, depth, facing))
        {
            if (InBounds(x, z) && (IsRiverChannel(x, z) || (!riverOnly && TerrainDefs.IsWater(TerrainAt(x, z)))))
            {
                return true;
            }
        }
        return false;
    }

    private static IEnumerable<(int X, int Z)> FrontRow(int anchorX, int anchorZ, int width, int depth, Facing facing)
    {
        switch (facing)
        {
            case Facing.North:
                for (int x = anchorX; x < anchorX + width; x++)
                {
                    yield return (x, anchorZ - 1);
                }
                break;
            case Facing.South:
                for (int x = anchorX; x < anchorX + width; x++)
                {
                    yield return (x, anchorZ + depth);
                }
                break;
            case Facing.East:
                for (int z = anchorZ; z < anchorZ + depth; z++)
                {
                    yield return (anchorX + width, z);
                }
                break;
            default:
                for (int z = anchorZ; z < anchorZ + depth; z++)
                {
                    yield return (anchorX - 1, z);
                }
                break;
        }
    }

    /// <summary>
    /// Whether a type can be built at a level: level 1 once its tier is unlocked (a buildable type of the
    /// unlocked tier or below) and, for a type a project unlocks (the Outpost, the Relay), that project
    /// is complete; a higher level once the research that unlocks it is complete.
    /// </summary>
    public bool IsUnlocked(BuildingType type, int level = 1)
    {
        BuildingDef def = BuildingDefs.For(type, level);
        if (!def.Buildable || def.Tier > UnlockedTier)
        {
            return false;
        }
        if (ResearchDefs.UnlockingBuilding(type) is ResearchProject unlocking && !IsResearched(unlocking))
        {
            return false;
        }
        return ResearchDefs.UnlockingLevel(type, level) is ResearchProject project ? IsResearched(project) : level == 1;
    }

    /// <summary>Whether the stockpile holds the building's whole cost at a level.</summary>
    public bool CanAfford(BuildingType type, int level = 1)
    {
        return HasAll(BuildingDefs.For(type, level).Cost);
    }

    /// <summary>
    /// What upgrading a building to its next level costs: the next level's cost less this level's, per
    /// resource, never below 0. Empty for a building at its top level.
    /// </summary>
    public IReadOnlyList<ResourceAmount> UpgradePrice(Building building)
    {
        if (building.Level >= BuildingDefs.Levels(building.Type))
        {
            return Array.Empty<ResourceAmount>();
        }
        return LevelPrice(building.Type, building.Level);
    }

    /// <summary>The price of going from a level to the next: the next level's cost less this level's, per resource, never below 0.</summary>
    private static List<ResourceAmount> LevelPrice(BuildingType type, int level)
    {
        var price = new List<ResourceAmount>();
        foreach (ResourceAmount cost in BuildingDefs.For(type, level + 1).Cost)
        {
            float have = 0f;
            foreach (ResourceAmount paid in BuildingDefs.For(type, level).Cost)
            {
                if (paid.Type == cost.Type)
                {
                    have += paid.Amount;
                }
            }
            if (cost.Amount > have)
            {
                price.Add(new ResourceAmount(cost.Type, cost.Amount - have));
            }
        }
        return price;
    }

    /// <summary>Whether a building can go up a level now: built, below its top, the next level unlocked, and its price held.</summary>
    public bool CanUpgrade(Building building)
    {
        return building.Built
            && building.Level < BuildingDefs.Levels(building.Type)
            && IsUnlocked(building.Type, building.Level + 1)
            && HasAll(UpgradePrice(building));
    }

    /// <summary>
    /// Takes a building up one level in place: pays the price, swaps in the next level's definition
    /// and recipes, and starts building the upgrade (the building stops until it is built; see
    /// <see cref="TryCancelConstruction"/>). Everything else stays (id, position, on/off, queue or
    /// hold, choices, buffers); a running cycle finishes at the new speed once built, and a level that
    /// burns no fuel puts out its fire. False, changing nothing, when it cannot (see <see cref="CanUpgrade"/>).
    /// </summary>
    public bool TryUpgrade(int id)
    {
        Building? building = BuildingById(id);
        if (building is null || !CanUpgrade(building))
        {
            return false;
        }
        foreach (ResourceAmount cost in UpgradePrice(building))
        {
            AddToStockpile(cost.Type, -cost.Amount);
            building.Paid.Add(cost);
        }
        building.UpgradingFrom = building.Level;
        building.SetLevel(building.Level + 1);
        building.BuildLeft = building.Def.BuildSeconds;
        if (!building.Def.BurnsFuel)
        {
            // The unit in its fire was spent when taken; the new level runs on Power alone.
            building.Burning = null;
            building.BurnLeft = 0f;
        }
        RecomputeNetwork();
        return true;
    }

    /// <summary>
    /// Places a building as the player does: the spot must pass <see cref="CanPlace"/>, a hub must
    /// find a free slot (<see cref="NoHubSlotFor"/>), and the building must be unlocked and affordable. Its cost is deducted and it starts
    /// under construction (see <see cref="BuildingDef.BuildSeconds"/>); a refused placement changes nothing.
    /// </summary>
    public bool TryPlaceBuilding(BuildingType type, int anchorX, int anchorZ, Facing facing, int level = 1)
    {
        if (Scouting || !CanPlace(type, anchorX, anchorZ, facing) || NoHubSlotFor(type, anchorX, anchorZ, facing)
            || !IsUnlocked(type, level) || !CanAfford(type, level))
        {
            return false;
        }

        foreach (ResourceAmount cost in BuildingDefs.For(type, level).Cost)
        {
            AddToStockpile(cost.Type, -cost.Amount);
        }
        AddBuilding(type, anchorX, anchorZ, facing, level, built: false);
        return true;
    }

    /// <summary>The building with an id, or null.</summary>
    public Building? BuildingById(int id)
    {
        return _buildings.Find(b => b.Id == id);
    }

    /// <summary>The built building with an id, or null for none or one under construction (whose settings cannot change).</summary>
    private Building? BuiltById(int id)
    {
        return BuildingById(id) is { Built: true } building ? building : null;
    }

    /// <summary>What cancelling a building under construction gives back: a new building's whole cost, or an upgrade's price (empty for a built building).</summary>
    public IReadOnlyList<ResourceAmount> CancelRefund(Building building)
    {
        if (building.Built)
        {
            return Array.Empty<ResourceAmount>();
        }
        return building.UpgradingFrom == 0 ? new List<ResourceAmount>(building.Paid) : LevelPrice(building.Type, building.UpgradingFrom);
    }

    /// <summary>
    /// Cancels a building under construction, with a full refund. A new building goes, refunding its
    /// whole cost; an upgrade goes back to the level it came from, refunding the upgrade's price, and
    /// works again as it did. False when there is no such building or it is built.
    /// </summary>
    public bool TryCancelConstruction(int id)
    {
        Building? building = BuildingById(id);
        if (building is null || building.Built)
        {
            return false;
        }
        IReadOnlyList<ResourceAmount> refund = CancelRefund(building);
        foreach (ResourceAmount amount in refund)
        {
            AddToStockpile(amount.Type, amount.Amount);
        }
        if (building.UpgradingFrom == 0)
        {
            RemoveBuilding(building);
            return true;
        }
        int keep = Math.Max(0, building.Paid.Count - refund.Count);
        building.Paid.RemoveRange(keep, building.Paid.Count - keep);
        building.SetLevel(building.UpgradingFrom);
        building.UpgradingFrom = 0;
        building.BuildLeft = 0f;
        RecomputeNetwork();
        return true;
    }

    /// <summary>Finishes a building's construction: a new building's Depot truck arrives and its Forester plot is planted; an upgrade works at its new level.</summary>
    private void CompleteConstruction(Building building)
    {
        building.BuildLeft = 0f;
        bool upgrade = building.UpgradingFrom != 0;
        building.UpgradingFrom = 0;
        RecomputeNetwork();
        if (!upgrade)
        {
            TrucksOnBuildingsChanged(building, added: true);
            RenewablesOnBuildingAdded(building);
        }
    }

    /// <summary>The building whose footprint covers a fine cell, or null.</summary>
    public Building? BuildingAt(int x, int z)
    {
        if (!_occupied.Contains((x, z)))
        {
            return null;
        }
        return _buildings.Find(b => x >= b.AnchorX && x < b.AnchorX + b.Width && z >= b.AnchorZ && z < b.AnchorZ + b.Depth);
    }

    /// <summary>The switched-on extractors working a field right now (among whose worked fields it is).</summary>
    public List<Building> ExtractorsWorking(ResourceField field)
    {
        return _buildings.FindAll(b => b.Enabled && b.Built && b.Def.IsExtractor
            && b.WorkedFields.TryGetValue(field.Type, out ResourceField? worked) && ReferenceEquals(worked, field));
    }

    /// <summary>
    /// Switches a building on or off (never a permanent one, the HQ, nor a network building: an Outpost,
    /// a hub, or a Relay). Switching off drops the work in hand: progress
    /// goes back to 0, and a processor's running cycle ends with its inputs returned to
    /// the stockpile (fuel, once buildings burn it, will not be). False when there is
    /// no such building.
    /// </summary>
    public bool SetBuildingEnabled(int id, bool enabled)
    {
        Building? building = BuiltById(id);
        if (building is null || building.Def.Permanent || building.Def.IsHub)
        {
            return false;
        }
        if (building.Enabled && !enabled)
        {
            foreach (ResourceAmount input in RunningInputs(building))
            {
                AddToStockpile(input.Type, input.Amount);
            }
            building.Crafting = false;
            building.Progress = 0f;
            building.FieldProgress.Clear();
        }
        building.Enabled = enabled;
        RecomputeNetwork();
        return true;
    }

    /// <summary>The inputs a processor's running cycle has consumed (none when idle or not a processor).</summary>
    private static IReadOnlyList<ResourceAmount> RunningInputs(Building building)
    {
        return building.Crafting ? building.CycleInputs : Array.Empty<ResourceAmount>();
    }

    /// <summary>
    /// What a building would refund if destroyed now: half of everything it cost (its level's cost
    /// when placed, and each upgrade's price), rounded up per resource, plus the inputs of a processor's running cycle and everything in its
    /// buffers, in full.
    /// </summary>
    public IReadOnlyList<ResourceAmount> DestroyRefund(Building building)
    {
        var refund = new Dictionary<ResourceType, float>();
        var paid = new Dictionary<ResourceType, float>();
        foreach (ResourceAmount cost in building.Paid)
        {
            Add(paid, cost.Type, cost.Amount);
        }
        foreach ((ResourceType type, float amount) in paid)
        {
            Add(refund, type, Mathf.Ceil(amount * 0.5f));
        }
        foreach (ResourceAmount input in RunningInputs(building))
        {
            Add(refund, input.Type, input.Amount);
        }
        foreach ((ResourceType type, float amount) in building.Output)
        {
            Add(refund, type, amount);
        }
        foreach ((ResourceType type, float amount) in building.Payload)
        {
            Add(refund, type, amount);
        }
        foreach (ResourceAmount truck in TruckRefund(building))
        {
            Add(refund, truck.Type, truck.Amount);
        }
        var list = new List<ResourceAmount>();
        foreach ((ResourceType type, float amount) in refund)
        {
            list.Add(new ResourceAmount(type, amount));
        }
        return list;

        static void Add(Dictionary<ResourceType, float> into, ResourceType type, float amount)
        {
            into.TryGetValue(type, out float current);
            into[type] = current + amount;
        }
    }

    /// <summary>
    /// Destroys a building: removes it, frees its cells, and adds its refund
    /// (<see cref="DestroyRefund"/>) to the stockpile, even past a storage limit. False when there
    /// is no such building, it is permanent (the HQ), or it is under construction (see
    /// <see cref="TryCancelConstruction"/>).
    /// </summary>
    public bool TryDestroyBuilding(int id)
    {
        Building? building = BuildingById(id);
        if (building is null || building.Def.Permanent || !building.Built)
        {
            return false;
        }
        foreach (ResourceAmount amount in DestroyRefund(building))
        {
            AddToStockpile(amount.Type, amount.Amount);
        }
        RemoveBuilding(building);
        return true;
    }

    private void RemoveBuilding(Building building)
    {
        _buildings.Remove(building);
        if (ReferenceEquals(InteractTarget, building))
        {
            InteractTarget = null;
            InteractProgress = 0f;
        }
        for (int x = building.AnchorX; x < building.AnchorX + building.Width; x++)
        {
            for (int z = building.AnchorZ; z < building.AnchorZ + building.Depth; z++)
            {
                _occupied.Remove((x, z));
            }
        }
        _walk.CellsChanged(building.AnchorX, building.AnchorZ, building.AnchorX + building.Width - 1, building.AnchorZ + building.Depth - 1, opened: true);
        RecomputeNetwork();
        TrucksOnBuildingsChanged(building, added: false);
        RenewablesOnBuildingRemoved(building);
    }

    /// <summary>
    /// What a building is doing: Off when switched off; an extractor Works while it has a
    /// field (or one in range to take up), else is Idle with "No fields in range"; a
    /// processor Works during a cycle, else is Idle waiting for its missing inputs.
    /// </summary>
    public BuildingStatus BuildingStatusOf(Building building)
    {
        if (!building.Built)
        {
            return new BuildingStatus(BuildingState.Building, "Under construction");
        }
        if (!building.Enabled)
        {
            return new BuildingStatus(BuildingState.Off, "Switched off");
        }
        if (CapacityBlock(building) is string blocked)
        {
            return new BuildingStatus(BuildingState.Idle, blocked);
        }
        if (building.Def.StoreCapacity > 0f)
        {
            return building.Online
                ? new BuildingStatus(BuildingState.Working, null)
                : new BuildingStatus(BuildingState.Idle, "Offline: stores nothing");
        }
        if (building.Type == BuildingType.CargoLauncher)
        {
            return LauncherStatus(building);
        }
        if (building.Def.Researches)
        {
            return ActiveResearch is null
                ? new BuildingStatus(BuildingState.Idle, "No research running")
                : new BuildingStatus(BuildingState.Working, null);
        }
        if (building.Def.Solar && building.Online && Daylight <= 0f)
        {
            return new BuildingStatus(BuildingState.Idle, "Night: supplies nothing");
        }
        if (building.Def.TruckSlots > 0 && !building.Online)
        {
            return new BuildingStatus(BuildingState.Idle, "Offline: trucks stay parked");
        }
        if (building.Def.IsProvider)
        {
            if (building.Def.BurnsFuel && !HasFuel(building))
            {
                return new BuildingStatus(BuildingState.Idle, building.Online ? "Waiting for fuel" : "Offline: supplies nothing");
            }
            return building.Online
                ? new BuildingStatus(BuildingState.Working, null)
                : new BuildingStatus(BuildingState.Idle, "Offline: supplies nothing");
        }
        if (building.Def.ProduceSeconds > 0f && !building.Def.IsDeep)
        {
            return OutputOf(building) is ResourceType made
                ? UnitStatus(building, made, 1f)
                : new BuildingStatus(BuildingState.Working, null);
        }
        if (building.Def.IsExtractor)
        {
            if (!building.Online)
            {
                return new BuildingStatus(BuildingState.Idle, "Offline: outside the network");
            }
            IReadOnlyList<(ResourceField Field, float Share)> shares = WorkShares(building);
            if (shares.Count == 0)
            {
                // A deep level with no live field works the site around it, if any.
                if (DeepSiteAround(building) is not null && OutputOf(building) is ResourceType mined)
                {
                    return UnitStatus(building, mined, 1f);
                }
                return new BuildingStatus(BuildingState.Idle, "No fields in range");
            }
            foreach ((_, float share) in shares)
            {
                if (share > 0f)
                {
                    return new BuildingStatus(BuildingState.Working, null);
                }
            }
            ResourceField first = shares[0].Field;
            return UnitStatus(building, first.Type, Mathf.Min(first.Amount, 1f));
        }
        if (building.Recipe is not Recipe recipe)
        {
            return new BuildingStatus(BuildingState.Working, null);
        }
        if (!building.Online)
        {
            return new BuildingStatus(BuildingState.Idle, "Offline: outside the network");
        }
        if (building.Queues && !building.Crafting && building.Hold is HoldOrder hold && HoldReached(building, hold))
        {
            return new BuildingStatus(BuildingState.Idle, $"Holding: {hold.Target} {ResourceDefs.For(recipe.Outputs[0].Type).Name}");
        }
        if (building.Queues && !building.Crafting && building.Hold is null && building.Queue.Count == 0)
        {
            return new BuildingStatus(BuildingState.Idle, "Queue empty");
        }
        bool finished = building.Crafting && building.Progress >= recipe.CycleTime;
        if ((finished || !building.Crafting) && !OutputsFit(recipe))
        {
            return new BuildingStatus(BuildingState.Idle, StorageFull(FirstOutputWithoutRoom(recipe) ?? recipe.Outputs[0].Type));
        }
        bool needsFuel = building.Def.BurnsFuel && !HasFuel(building);
        if (building.Crafting && !finished && needsFuel)
        {
            return new BuildingStatus(BuildingState.Idle, "Waiting for fuel");
        }
        if (building.Crafting)
        {
            return new BuildingStatus(BuildingState.Working, null);
        }
        var missing = new List<string>();
        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            ResourceType type = ChosenInput(building, recipe, i);
            if (AtHand(building, type) < recipe.Inputs[i].Amount - RoomTolerance)
            {
                // On Auto with none at hand it waits for any of them.
                missing.Add(HasInputChoice(building, recipe, i) ? ResourceDefs.For(type).Name : recipe.InputName(i));
            }
        }
        if (missing.Count == 0)
        {
            return needsFuel
                ? new BuildingStatus(BuildingState.Idle, "Waiting for fuel")
                : new BuildingStatus(BuildingState.Working, null);
        }
        return new BuildingStatus(BuildingState.Idle, "Waiting for " + string.Join(", ", missing));
    }

    private Building AddBuilding(BuildingType type, int anchorX, int anchorZ, Facing facing, int level = 1, bool built = true)
    {
        var building = new Building(_nextBuildingId++, type, anchorX, anchorZ, facing, level);
        if (!built)
        {
            building.BuildLeft = building.Def.BuildSeconds;
        }
        _buildings.Add(building);
        for (int x = anchorX; x < anchorX + building.Width; x++)
        {
            for (int z = anchorZ; z < anchorZ + building.Depth; z++)
            {
                _occupied.Add((x, z));
            }
        }
        _walk.CellsChanged(anchorX, anchorZ, anchorX + building.Width - 1, anchorZ + building.Depth - 1, opened: false);
        RecomputeNetwork();
        if (built)
        {
            TrucksOnBuildingsChanged(building, added: true);
            RenewablesOnBuildingAdded(building);
        }
        return building;
    }

    // ---- Ship launch and landing -------------------------------------------

    /// <summary>Whether the next launch is a landed ship's relaunch (fuel only) rather than a new ship (the whole bill).</summary>
    public bool NextLaunchIsRelaunch => ShipsLanded > 0;

    /// <summary>What the next launch takes from storage: the fuel with a ship landed here, else the whole bill.</summary>
    public IReadOnlyList<ResourceAmount> NextLaunchCost => NextLaunchIsRelaunch ? RelaunchCost : LaunchCost;

    /// <summary>Whether storage holds what the next launch takes.</summary>
    public bool LaunchBillMet => HasAll(NextLaunchCost);

    /// <summary>The Shipyard a ship launches from: the first switched-on, online one, or null.</summary>
    public Building? LaunchShipyard => _buildings.Find(b => b.Type == BuildingType.Shipyard && b.Enabled && b.Online);

    /// <summary>
    /// A launch from a Shipyard needs its cost in storage (<see cref="NextLaunchCost"/>) and a
    /// Shipyard to launch from, and no ship standing on a Landing Pad here (that ship launches from
    /// its pad, <see cref="TryLaunchFromPad"/>).
    /// </summary>
    public bool CanLaunchShip()
    {
        return LaunchBillMet && LaunchShipyard is not null && ShipPad is null;
    }

    /// <summary>
    /// Takes the next launch's cost and records a launched ship: a landed ship relaunches for its
    /// fuel (one fewer stands here), otherwise a new ship takes the whole bill.
    /// </summary>
    public bool TryLaunchShip()
    {
        if (!CanLaunchShip())
        {
            return false;
        }

        bool relaunch = NextLaunchIsRelaunch;
        foreach (ResourceAmount cost in NextLaunchCost)
        {
            AddToStockpile(cost.Type, -cost.Amount);
        }
        if (relaunch)
        {
            ShipsLanded--;
        }
        ShipsLaunched++;
        Raise(new SimEvent(SimEventKind.ShipLaunched));
        return true;
    }

    /// <summary>
    /// A ship lands: it stands here ready to relaunch, and the character stands beside the Shipyard
    /// it launched from (by id), or beside the HQ when that Shipyard is gone or none was named.
    /// Held actions stop, as on a load.
    /// </summary>
    public void LandShip(int? shipyardId)
    {
        ShipsLanded++;
        StopWalking();
        Building? at = shipyardId is int id ? _buildings.Find(b => b.Id == id && b.Type == BuildingType.Shipyard) : null;
        at ??= _buildings.Find(b => b.Def.Storage == StorageRole.Hq);
        if (at is not null && SpotBeside(at) is Vector3 spot)
        {
            Player.Position = spot;
        }
    }

    /// <summary>The walkable cell beside a building's footprint nearest the middle of its front, as a cell center; null when none.</summary>
    private Vector3? SpotBeside(Building building)
    {
        Vector3 front = building.Position + FrontOf(building) * (Mathf.Max(building.Width, building.Depth) * 0.5f + 0.5f);
        Vector3? best = null;
        float bestDistance = float.MaxValue;
        for (int x = building.AnchorX - 1; x <= building.AnchorX + building.Width; x++)
        {
            for (int z = building.AnchorZ - 1; z <= building.AnchorZ + building.Depth; z++)
            {
                if (!IsBeside(building, x, z) || !PlayerCanWalk(x, z))
                {
                    continue;
                }
                Vector3 center = CellCenter(x, z);
                float distance = center.DistanceSquaredTo(front);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = center;
                }
            }
        }
        return best;
    }

    // ---- Resource fields -------------------------------------------------

    /// <summary>The field covering a fine cell, or null.</summary>
    public ResourceField? FieldAt(int x, int z)
    {
        _fieldsByMapCell.TryGetValue((MapCellOf(x), MapCellOf(z)), out ResourceField? field);
        return field;
    }

    /// <summary>Distance from a point to the nearest point of a field's square (0 inside).</summary>
    public static float DistanceToField(Vector3 point, ResourceField field)
    {
        float size = field.Width;
        float dx = Mathf.Max(Mathf.Max(field.MinX - point.X, 0f), point.X - (field.MinX + size));
        float dz = Mathf.Max(Mathf.Max(field.MinZ - point.Z, 0f), point.Z - (field.MinZ + size));
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Non-depleted fields of a type within a radius of a point.</summary>
    public List<ResourceField> FieldsInRange(Vector3 point, float radius, ResourceType type)
    {
        return FieldsInRange(point, radius, new[] { type });
    }

    /// <summary>Non-depleted fields of any of the given types within a radius of a point.</summary>
    public List<ResourceField> FieldsInRange(Vector3 point, float radius, IReadOnlyList<ResourceType> types)
    {
        var result = new List<ResourceField>();
        int minX = MapCellOf((int)Mathf.Floor(point.X - radius));
        int maxX = MapCellOf((int)Mathf.Floor(point.X + radius));
        int minZ = MapCellOf((int)Mathf.Floor(point.Z - radius));
        int maxZ = MapCellOf((int)Mathf.Floor(point.Z + radius));
        if ((long)(maxX - minX + 1) * (maxZ - minZ + 1) >= _fields.Count)
        {
            foreach (ResourceField field in _fields)
            {
                if (Contains(types, field.Type) && field.Workable && DistanceToField(point, field) <= radius)
                {
                    result.Add(field);
                }
            }
            return result;
        }
        // A small radius looks up only the map cells it covers (a field is indexed under each of its cells).
        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                if (_fieldsByMapCell.TryGetValue((x, z), out ResourceField? field) && !result.Contains(field)
                    && Contains(types, field.Type) && field.Workable && DistanceToField(point, field) <= radius)
                {
                    result.Add(field);
                }
            }
        }
        result.Sort((a, b) => a.Id.CompareTo(b.Id));
        return result;
    }

    /// <summary>Adds a field; without an amount it takes its biome's amount for the type.</summary>
    private ResourceField AddField(ResourceType type, int mapX, int mapZ, float? amount = null)
    {
        float initial = amount ?? BiomeDefs.For(MapBiomeAt(mapX, mapZ)).FieldAmount(type);
        var field = new ResourceField(_nextFieldId++, type, mapX, mapZ, initial);
        RegisterField(field);
        return field;
    }

    /// <summary>Adds a field to the list and indexes it under every map cell it covers; discovers it when any is explored.</summary>
    private void RegisterField(ResourceField field)
    {
        _fieldsVersion++;
        _fields.Add(field);
        bool seen = false;
        for (int x = field.MapX; x < field.MapX + field.Size; x++)
        {
            for (int z = field.MapZ; z < field.MapZ + field.Size; z++)
            {
                _fieldsByMapCell[(x, z)] = field;
                seen |= IsExplored(x, z);
            }
        }
        _walk.CellsChanged(field.MapX * FineCellsPerMapCell, field.MapZ * FineCellsPerMapCell,
            (field.MapX + field.Size) * FineCellsPerMapCell - 1, (field.MapZ + field.Size) * FineCellsPerMapCell - 1, opened: false);
        if (seen)
        {
            DiscoverField(field);
        }
    }

    private void UnregisterField(ResourceField field)
    {
        // Its cells are walkable now, which may open a way to a collector a truck could not reach.
        _unreachable.Clear();
        _fieldsVersion++;
        _fields.Remove(field);
        for (int x = field.MapX; x < field.MapX + field.Size; x++)
        {
            for (int z = field.MapZ; z < field.MapZ + field.Size; z++)
            {
                _fieldsByMapCell.Remove((x, z));
            }
        }
        _walk.CellsChanged(field.MapX * FineCellsPerMapCell, field.MapZ * FineCellsPerMapCell,
            (field.MapX + field.Size) * FineCellsPerMapCell - 1, (field.MapZ + field.Size) * FineCellsPerMapCell - 1, opened: true);
        if (ReferenceEquals(HarvestTarget, field))
        {
            HarvestTarget = null;
        }
    }

    private void RemoveField(ResourceField field)
    {
        UnregisterField(field);
        foreach (Building building in _buildings)
        {
            if (building.WorkedFields.TryGetValue(field.Type, out ResourceField? worked) && ReferenceEquals(worked, field))
            {
                building.WorkedFields.Remove(field.Type);
            }
        }
        if (field.Owner is Building owner && ReferenceEquals(owner.Plot, field))
        {
            owner.Plot = null;
            owner.PlotWait = owner.Def.Plot!.Value.RegrowSeconds;
        }
    }

    // ---- Player hand-harvest --------------------------------------------

    private static bool Contains(IReadOnlyList<ResourceType> types, ResourceType type)
    {
        foreach (ResourceType candidate in types)
        {
            if (candidate == type)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The nearest hand-harvestable field within reach (a Crude Oil field needs an Oil
    /// Well). A new target drops any partial progress.
    /// </summary>
    private void UpdateHarvestTarget()
    {
        ResourceField? best = null;
        float bestDistance = HarvestRange;
        foreach (ResourceField field in FieldsInRange(Player.Position, HarvestRange, ResourceDefs.HandHarvestables))
        {
            float distance = DistanceToField(Player.Position, field);
            if (distance <= bestDistance)
            {
                bestDistance = distance;
                best = field;
            }
        }
        if (!ReferenceEquals(best, HarvestTarget))
        {
            HarvestProgress = 0f;
        }
        HarvestTarget = best;
    }

    /// <summary>Works toward one unit of the target at its gather time, then takes it.</summary>
    private void Harvest(double dt)
    {
        ResourceField? field = HarvestTarget;
        if (field is null || HarvestBlocked)
        {
            return;
        }

        HarvestProgress += (float)dt * HandGatherSpeed / GatherSeconds(field.Type);
        if (HarvestProgress >= 1f)
        {
            HarvestProgress = 0f;
            TakeUnit(field);
        }
    }

    /// <summary>
    /// How much faster the player gathers by hand than a level 1 extractor (whose time per unit is
    /// the resource's gather time).
    /// </summary>
    public const float HandGatherSpeed = 4f / 3f;

    private static float GatherSeconds(ResourceType type)
    {
        return ResourceDefs.For(type).GatherSeconds
            ?? throw new InvalidOperationException($"{type} has no gather time");
    }

    /// <summary>Moves one unit (or what is left) from a field to the stockpile, removing the field when it empties.</summary>
    private void TakeUnit(ResourceField field)
    {
        AddToStockpile(field.Type, TakeFromField(field));
    }

    /// <summary>Takes one unit (or what is left) from a field, removing it when it empties; returns the amount.</summary>
    private float TakeFromField(ResourceField field)
    {
        float take = Mathf.Min(field.Amount, 1f);
        field.Amount -= take;
        Count(_gathered, field.Type, take);
        if (field.Depleted)
        {
            OnFieldDepleted(field);
            RemoveField(field);
        }
        return take;
    }

    // ---- Buildings -------------------------------------------------------

    private void StepBuildings(double dt)
    {
        StepConstruction(dt);
        StepCapacity(dt);
        foreach (Building building in _buildings)
        {
            if (!building.Enabled || !building.Built)
            {
                continue;
            }
            if (building.Def.Plot is not null)
            {
                StepForester(building, dt);
                continue;
            }
            if (building.Def.IsCollector && !building.Online)
            {
                // A collector works only on the network; going offline drops the unit in hand.
                building.Progress = 0f;
                building.FieldProgress.Clear();
                continue;
            }
            if (building.Def.IsDeep)
            {
                StepDeep(building, dt);
                continue;
            }
            if (building.Def.ProduceSeconds > 0f)
            {
                StepProducer(building, dt);
                continue;
            }
            if (building.Type == BuildingType.CargoLauncher)
            {
                StepLauncher(building);
                continue;
            }
            if (building.Def.IsExtractor)
            {
                StepExtractor(building, dt);
                continue;
            }

            if (building.Recipe is not null)
            {
                StepProcessor(building, dt);
            }
        }
        StepResearch(dt);
    }

    /// <summary>Counts every construction down at a flat rate, wherever it is and whatever its power or network.</summary>
    private void StepConstruction(double dt)
    {
        List<Building>? done = null;
        foreach (Building building in _buildings)
        {
            if (building.Built)
            {
                continue;
            }
            building.BuildLeft -= (float)dt;
            if (building.BuildLeft <= 0f)
            {
                (done ??= new List<Building>()).Add(building);
            }
        }
        if (done is not null)
        {
            foreach (Building building in done)
            {
                CompleteConstruction(building);
            }
        }
    }

    /// <summary>
    /// An extractor's step: it works its field of every type whose next unit has room, sharing its
    /// speed evenly among them; a type without room holds its progress.
    /// </summary>
    private void StepExtractor(Building building, double dt)
    {
        RefreshWorkedFields(building);
        IReadOnlyList<ResourceType> works = building.Def.Works;
        // Which types have room, decided before any unit is delivered; on the stack, as this runs every tick.
        Span<bool> active = stackalloc bool[works.Count];
        int count = 0;
        for (int i = 0; i < works.Count; i++)
        {
            if (building.WorkedFields.TryGetValue(works[i], out ResourceField? field) && UnitHasRoom(building, works[i], Mathf.Min(field.Amount, 1f)))
            {
                active[i] = true;
                count++;
            }
        }
        if (count == 0)
        {
            return;
        }
        float gain = (float)dt * WorkSpeed(building) / count;
        for (int i = 0; i < works.Count; i++)
        {
            if (!active[i])
            {
                continue;
            }
            ResourceType type = works[i];
            float progress = building.FieldProgress.GetValueOrDefault(type) + gain;
            float perUnit = building.Def.UnitSeconds(type);
            if (progress >= perUnit)
            {
                progress -= perUnit;
                PutUnit(building, type, TakeFromField(building.WorkedFields[type]));
            }
            building.FieldProgress[type] = progress;
        }
    }

    /// <summary>The worked types whose next unit has room, in the extractor's Works order.</summary>
    private List<ResourceType> ActiveTypes(Building building, IReadOnlyDictionary<ResourceType, ResourceField> fields)
    {
        var active = new List<ResourceType>();
        foreach (ResourceType type in building.Def.Works)
        {
            if (fields.TryGetValue(type, out ResourceField? field) && UnitHasRoom(building, type, Mathf.Min(field.Amount, 1f)))
            {
                active.Add(type);
            }
        }
        return active;
    }

    /// <summary>
    /// Looks again for an extractor's fields when the world's fields changed since it last looked or
    /// one of its fields is worked out. A type that loses its last field loses its progress.
    /// </summary>
    private void RefreshWorkedFields(Building building)
    {
        if (WorkedFieldsCurrent(building))
        {
            return;
        }
        building.FieldsSeen = _fieldsVersion;
        Dictionary<ResourceType, ResourceField> fields = FieldsToWork(building);
        building.WorkedFields.Clear();
        foreach ((ResourceType type, ResourceField field) in fields)
        {
            building.WorkedFields[type] = field;
        }
        foreach (ResourceType type in building.Def.Works)
        {
            if (!fields.ContainsKey(type))
            {
                building.FieldProgress.Remove(type);
            }
        }
    }

    /// <summary>Whether an extractor's worked fields still stand: no field changed since it looked, and none is worked out.</summary>
    private bool WorkedFieldsCurrent(Building building)
    {
        if (building.FieldsSeen != _fieldsVersion)
        {
            return false;
        }
        foreach (ResourceField field in building.WorkedFields.Values)
        {
            if (!field.Workable)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// The field an extractor would work of each type: the one it works while that lasts, else the
    /// nearest workable field of that type in its work area.
    /// </summary>
    private Dictionary<ResourceType, ResourceField> FieldsToWork(Building building)
    {
        var fields = new Dictionary<ResourceType, ResourceField>();
        var distances = new Dictionary<ResourceType, float>();
        Vector3 center = building.Position;
        foreach (ResourceField field in FieldsInRange(center, WorkRadius(building.Def), building.Def.Works))
        {
            if (building.WorkedFields.TryGetValue(field.Type, out ResourceField? kept) && kept.Workable)
            {
                fields[field.Type] = kept;
                distances[field.Type] = -1f;
                continue;
            }
            float distance = DistanceToField(center, field);
            if (distance < distances.GetValueOrDefault(field.Type, float.MaxValue))
            {
                fields[field.Type] = field;
                distances[field.Type] = distance;
            }
        }
        return fields;
    }

    /// <summary>The fields an extractor works now: its worked fields while current, else what it would take up.</summary>
    private IReadOnlyDictionary<ResourceType, ResourceField> FieldsWorkedNow(Building building)
    {
        if (WorkedFieldsCurrent(building))
        {
            return building.WorkedFields;
        }
        return FieldsToWork(building);
    }

    /// <summary>
    /// The share of an extractor's speed each type gets now: the types whose next unit has room
    /// split it evenly; a worked type without room gets 0.
    /// </summary>
    public IReadOnlyList<(ResourceField Field, float Share)> WorkShares(Building building)
    {
        IReadOnlyDictionary<ResourceType, ResourceField> fields = FieldsWorkedNow(building);
        List<ResourceType> active = ActiveTypes(building, fields);
        var shares = new List<(ResourceField, float)>();
        foreach (ResourceType type in building.Def.Works)
        {
            if (fields.TryGetValue(type, out ResourceField? field))
            {
                shares.Add((field, active.Contains(type) ? 1f / active.Count : 0f));
            }
        }
        return shares;
    }

    private void StepProcessor(Building building, double dt)
    {
        if (!building.Online)
        {
            // Offline it works on nothing: the cycle holds, and only the unit already burning burns out.
            building.BurnLeft = Math.Max(0f, building.BurnLeft - (float)dt);
            return;
        }
        FollowQueue(building);
        Recipe recipe = building.Recipe!;
        float speed = WorkSpeed(building);
        if (!building.Crafting)
        {
            if (building.Queues && !WantsCycle(building))
            {
                // Idle with nothing queued (or its stock held): no new fuel, but the unit already burning burns out.
                building.BurnLeft = Math.Max(0f, building.BurnLeft - (float)dt);
                return;
            }
            if (speed <= 0f || !InputsAvailable(building, recipe) || !OutputsFit(recipe)
                || (building.Def.BurnsFuel && !HasFuel(building)))
            {
                return;
            }
            ConsumeInputs(building, recipe);
            building.Crafting = true;
            building.Progress = 0f;
        }

        if (building.Progress < recipe.CycleTime)
        {
            // A fuel burner's cycle runs only while a unit burns.
            if (building.Def.BurnsFuel && !Burn(building, dt))
            {
                return;
            }
            building.Progress = Mathf.Min(building.Progress + (float)dt * speed, recipe.CycleTime);
        }

        // A finished cycle's output waits in the building until it fits somewhere.
        if (building.Progress >= recipe.CycleTime && Deliver(recipe))
        {
            building.Crafting = false;
            building.Progress = 0f;
            building.CycleInputs.Clear();
            CountFinishedCycle(building, recipe);
            TakeUpPendingRecipe(building);
        }
    }

    /// <summary>Whether the inputs are at hand in storage.</summary>
    private bool InputsAvailable(Building building, Recipe recipe)
    {
        foreach (ResourceAmount input in ResolvedInputs(building, recipe))
        {
            if (AtHand(building, input.Type) < input.Amount - RoomTolerance)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Takes a cycle's inputs from storage.</summary>
    private void ConsumeInputs(Building building, Recipe recipe)
    {
        building.CycleInputs.Clear();
        foreach (ResourceAmount input in ResolvedInputs(building, recipe))
        {
            building.CycleInputs.Add(input);
            AddToStockpile(input.Type, -input.Amount);
        }
    }

    /// <summary>Whether a collector's buffer has room for a unit of a resource: each resource has its own limit.</summary>
    private static bool BufferHasRoom(Building building, ResourceType type, float amount)
    {
        return building.Output.GetValueOrDefault(type) + amount <= building.Def.OutputBuffer + RoomTolerance;
    }

    /// <summary>
    /// Whether a collector's unit has somewhere to go: storage for a resource the network transfers,
    /// else its output buffer (for hand collection and trucks).
    /// </summary>
    private bool UnitHasRoom(Building building, ResourceType type, float amount)
    {
        return Transfers(type) ? HasRoom(type, amount) : BufferHasRoom(building, type, amount);
    }

    /// <summary>Puts a collector's unit into storage when the network transfers its resource, else into its buffer.</summary>
    private void PutUnit(Building building, ResourceType type, float amount)
    {
        if (Transfers(type))
        {
            AddToStockpile(type, amount);
        }
        else
        {
            Put(building.Output, type, amount);
        }
    }

    /// <summary>A collector's state when its next unit is ready: working, or waiting for room.</summary>
    private BuildingStatus UnitStatus(Building building, ResourceType type, float amount)
    {
        if (UnitHasRoom(building, type, amount))
        {
            return new BuildingStatus(BuildingState.Working, null);
        }
        return new BuildingStatus(BuildingState.Idle, Transfers(type) ? StorageFull(type) : "Full: waiting for pickup");
    }

    /// <summary>Puts a finished cycle's outputs into storage when they fit; false (the cycle waits) when they do not.</summary>
    private bool Deliver(Recipe recipe)
    {
        if (!OutputsFit(recipe))
        {
            return false;
        }
        ProduceOutputs(recipe);
        return true;
    }

    private bool HasAll(IReadOnlyList<ResourceAmount> amounts)
    {
        foreach (ResourceAmount amount in amounts)
        {
            _stockpile.TryGetValue(amount.Type, out float have);
            if (have < amount.Amount)
            {
                return false;
            }
        }
        return true;
    }


    private void ProduceOutputs(Recipe recipe)
    {
        foreach (ResourceAmount output in recipe.Outputs)
        {
            AddToStockpile(output.Type, output.Amount);
            Count(_made, output.Type, output.Amount);
        }
    }

    private void AddToStockpile(ResourceType type, float amount)
    {
        _stockpile.TryGetValue(type, out float current);
        _stockpile[type] = current + amount;
        if (amount > 0f)
        {
            Discover(type);
        }
    }
}
