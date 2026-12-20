using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets.Buildings;

/// <summary>
/// A placed building. Its anchor (minimum-corner fine cell) and facing are its
/// authoritative placement; the footprint size and center Position are derived
/// from them. An extractor (Mine, Lumber Camp) works resource fields within its
/// work area; a processor (Smelter, Refinery) runs a Recipe against the shared
/// stockpile.
/// </summary>
public sealed class Building
{
    public int Id { get; }
    public BuildingType Type { get; }

    /// <summary>Its level, 1 to <see cref="BuildingDefs.Levels"/> (1 for every building but a leveled family's).</summary>
    public int Level { get; private set; }

    /// <summary>Its definition at its level.</summary>
    public BuildingDef Def { get; private set; }

    /// <summary>What it has cost in all: its level's cost when placed, plus each upgrade's price (half comes back when destroyed).</summary>
    public List<ResourceAmount> Paid { get; } = new();
    public int AnchorX { get; private set; }
    public int AnchorZ { get; private set; }
    public Facing Facing { get; }
    /// <summary>The recipes it can run at its level (none for a building that is not a processor), the default first.</summary>
    public IReadOnlyList<Recipe> Recipes { get; private set; }

    /// <summary>
    /// Whether it crafts from a queue of orders (see Simulation.QueueCraft): every processor but one
    /// that makes from nothing and burns no fuel (the Electrolyzer, Brine Well), which runs its recipe
    /// until storage is full.
    /// </summary>
    public bool Queues { get; private set; }

    /// <summary>A queueing processor's orders, the first crafting; at most Simulation.MaxQueue.</summary>
    public List<CraftOrder> Queue { get; } = new();

    /// <summary>A queueing processor's hold (Hold mode, with an empty queue), or null in Queue mode.</summary>
    public HoldOrder? Hold { get; set; }

    /// <summary>
    /// The index of the recipe it runs: a queueing processor's first order's (or its last when the
    /// queue is empty), else the one chosen with Simulation.SetRecipe.
    /// </summary>
    public int RecipeIndex { get; set; }

    /// <summary>A recipe chosen for a running processor while a cycle runs, taken up when the cycle finishes; null for none.</summary>
    public int? PendingRecipe { get; set; }

    /// <summary>The recipe it runs, or null for a building that is not a processor.</summary>
    public Recipe? Recipe => Recipes.Count > 0 ? Recipes[RecipeIndex] : null;

    /// <summary>The choice for each input with alternatives, by recipe and input index: a type, or absent for Auto.</summary>
    public Dictionary<(int Recipe, int Input), ResourceType> InputChoices { get; } = new();

    /// <summary>The inputs the running cycle took (refunded if the building is destroyed mid-cycle).</summary>
    public List<ResourceAmount> CycleInputs { get; } = new();

    /// <summary>Seconds left to build it (or its upgrade); 0 once built. Under construction it only occupies its cells.</summary>
    public float BuildLeft { get; set; }

    /// <summary>Whether it is built (not under construction).</summary>
    public bool Built => BuildLeft <= 0f;

    /// <summary>The level an upgrade under construction goes back to if cancelled; 0 when no upgrade is building.</summary>
    public int UpgradingFrom { get; set; }

    /// <summary>How far its construction has come, 0 to 1 (1 once built).</summary>
    public float BuildProgress => Built ? 1f : Mathf.Clamp(1f - BuildLeft / Def.BuildSeconds, 0f, 1f);

    /// <summary>Whether the building runs; a switched-off building does nothing (see Simulation.SetBuildingEnabled).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Whether it is on the HQ network (see Simulation.RecomputeNetwork).</summary>
    public bool Online { get; set; }

    /// <summary>
    /// The anchor (the HQ or an Outpost) it belongs to, worked out with the network and never saved:
    /// an anchor's is itself, a hub's the anchor whose slot it holds, a Relay's the nearest online
    /// anchor, and a covered building's the nearest anchor among those covering it or holding the
    /// hubs that do. Null when it belongs to none (offline).
    /// </summary>
    public Building? Anchor { get; internal set; }

    /// <summary>A Relay's or Outpost's link toward the HQ (the Relay or anchor it was reached from), or null.</summary>
    public Building? LinkedFrom { get; internal set; }

    /// <summary>How many Relays stand between an online Relay or Outpost and the HQ, itself included for a Relay.</summary>
    public int RelayHops { get; internal set; }

    /// <summary>Its output buffer: units waiting to be collected (or, online, to drain into storage).</summary>
    public Dictionary<ResourceType, float> Output { get; } = new();

    /// <summary>The units in the output buffer, of every type.</summary>
    public float OutputCount
    {
        get
        {
            float count = 0f;
            foreach (float amount in Output.Values)
            {
                count += amount;
            }
            return count;
        }
    }

    /// <summary>The fuel burning now, or null; it is spent once taken.</summary>
    public ResourceType? Burning { get; set; }

    /// <summary>Seconds left on the unit burning now.</summary>
    public float BurnLeft { get; set; }

    /// <summary>A Battery Bank's stored Power, in Power-seconds.</summary>
    public float Charge { get; set; }

    /// <summary>The fuel it burns: one by name, or null for Best (the longest-burning one at hand).</summary>
    public ResourceType? FuelChoice { get; set; }

    /// <summary>A Cargo Launcher's manifest: up to four lines of a resource and an amount (SimulationLauncher).</summary>
    public List<ResourceAmount> Manifest { get; } = new();

    /// <summary>What a Cargo Launcher has loaded of its manifest, waiting on its pad.</summary>
    public Dictionary<ResourceType, float> Payload { get; } = new();

    /// <summary>Whether a Cargo Launcher launches by itself whenever it can.</summary>
    public bool RepeatLaunch { get; set; }

    /// <summary>A Silo's chosen Bulk resource (see Simulation.SetSiloResource).</summary>
    public ResourceType SiloResource { get; set; } = ResourceType.Wood;

    /// <summary>
    /// Extractor: the field it works of each type in its work area (one per type, kept while it
    /// lasts); see Simulation.StepExtractor.
    /// </summary>
    public Dictionary<ResourceType, ResourceField> WorkedFields { get; } = new();

    /// <summary>Extractor: seconds toward the next unit of each worked type.</summary>
    public Dictionary<ResourceType, float> FieldProgress { get; } = new();

    /// <summary>The simulation's field version when it last looked for fields (-1: never).</summary>
    internal int FieldsSeen { get; set; } = -1;

    // Collector without a field: seconds toward the next unit.
    // Processor: seconds into the current cycle, and whether a cycle is running.
    public bool Crafting { get; set; }
    public float Progress { get; set; }

    /// <summary>What a collector with a choice yields (the Quarry, a motherlode's Deep Mine or Deep Well); see Simulation.OutputChoices.</summary>
    public ResourceType? OutputChoice { get; set; }

    /// <summary>The motherlode a deep level works beside it while no live field is in range, or null.</summary>
    public ResourceField? SiteMotherlode { get; set; }

    /// <summary>The worked-out deposit a deep level works beside it while no live field is in range, or null.</summary>
    public ResourceType? SiteDeposit { get; set; }

    /// <summary>A Forester's field while it has one (growing or grown); null while the plot stands bare.</summary>
    public ResourceField? Plot { get; set; }

    /// <summary>Seconds left before a bare Forester plot plants again.</summary>
    public float PlotWait { get; set; }

    public Building(int id, BuildingType type, int anchorX, int anchorZ, Facing facing, int level = 1)
    {
        Id = id;
        Type = type;
        AnchorX = anchorX;
        AnchorZ = anchorZ;
        Facing = facing;
        Def = BuildingDefs.For(type, level);
        Recipes = Telaelus.Sim.Planets.Buildings.Recipes.For(type, level);
        SetLevel(level);
        Paid.AddRange(Def.Cost);
    }

    /// <summary>Takes a level's definition and recipes (on placing, and on an upgrade); the footprint is the same at every level.</summary>
    internal void SetLevel(int level)
    {
        Level = level;
        Def = BuildingDefs.For(Type, level);
        Recipes = Telaelus.Sim.Planets.Buildings.Recipes.For(Type, level);
        Queues = Recipes.Count > 0 && (Def.BurnsFuel || Recipes.Any(recipe => recipe.Inputs.Count > 0));
    }

    public int Width => Def.Footprint(Facing).Width;

    public int Depth => Def.Footprint(Facing).Depth;

    /// <summary>World-space center of the footprint (derived, not stored).</summary>
    public Vector3 Position => Def.Center(AnchorX, AnchorZ, Facing);
}
