# Buildings Blueprint

## Overview

Buildings are placed on the fine grid and run the production chain that turns raw resources into
fuel and then into ship parts. Building the ship's parts and its fuel lets the player launch a
ship from a Shipyard, which closes the on-planet loop and flies the ship into space (space.md).

## Current state

### Building types and definitions

- `BuildingType` has forty-three values: the leveled families **Mine**, **Lumber Camp**,
  **Smelter**, **Oil Well**, **Water Pump**, **Sand Collector**, and **Kiln** (three levels each,
  Levels below), the **Sand Pit**, the **Refinery**, the **HQ**, the storage buildings **Silo**,
  **Stockyard**, **Tank Farm**, **Warehouse**, and **Vault**, the network buildings **Small Hub**
  (three levels), **Relay**, and **Outpost**, the **Landing Pad**, the **Cargo Launcher**, the generators **Water Wheel** and **Burner
  Generator**, the **Glassworks**, the **Depot**, the renewables **Forester**, **Quarry**, and
  **Rock Crusher**, the powered refining **Electrolyzer**, **Fuel Plant**, and **Chemical Plant**,
  the parts buildings **Fabricator**, **Electronics Works**, **Assembly Plant**, and **Shipyard**,
  the later tiers' **Sawmill**, **Concrete Mixer**, **Brine Well**, **Semiconductor Fab**, and
  **Enrichment Plant**, the power buildings **Solar Array**, **Battery Bank**, and **Fission
  Reactor**, and the **Research Lab**.
- Each type has a `BuildingDef` (in `BuildingDefs`): a display name, a footprint in fine cells
  (width along X, depth along Z when facing North), a cost, a speed, and for an extractor, the
  deposit types it works (`Works`; a building is an extractor when the list is not empty) and its
  base work radius (`WorkRadius`; the radius it works now is `Simulation.WorkRadius(def)`, the base
  widened by the reach research part, research.md). It also has its `StorageRole` (None, Hq, Silo, ClassStore with the class it
  `StoresClass`, or Warehouse), the `CargoPool` it adds, whether it is `Permanent` (cannot be
  switched off or destroyed), whether it is `Buildable` (placed by the player; the world places
  the HQ), its `Network` role (None, Anchor, Hub, or Relay; `IsHub` for any but None, with `IsAnchor`,
  `IsRelay`, and `TakesSlot` for a hub) with its `CoverageRadius`, a Relay's `LinkRadius`, an
  anchor's `HubReach`, `HubSlots`, and `PadOffset`, and the sizes of
  a collector's output buffer (`OutputBuffer`, units; processors have none). It
  has a `Tier` (1 to 4, see Tiers below), the capacity it `Draws` and `Supplies`
  (maps from `CapacityType` to amount; `Draw(type)` and `Supply(type)` read 0 for a type not
  listed, and `IsProvider` when it supplies any), `BurnsFuel` (it burns fuel from storage), and
  its `Placement` rule (Standard, FacingWater, FacingRiver, OnSand,
  OnSaltFlat, or the renewables' two).

  | Type        | Footprint | Cost                       | Works                             | Work radius |
  |-------------|-----------|----------------------------|-----------------------------------|-------------|
  | Lumber Camp | 6 x 6     | 10 Wood                    | Wood                              | 14 units    |
  | Mine        | 6 x 6     | 25 Wood, 15 Stone          | Iron Ore, Copper Ore, Coal, Stone, Bauxite, Quartz, Limestone, Sulfur, Titanium Ore | 14 units    |
  | Sand Pit    | 6 x 6     | 20 Wood, 10 Stone          | Sand                              | 14 units    |
  | Smelter     | 8 x 8     | 40 Stone, 15 Wood          |                                   |             |
  | Oil Well    | 6 x 6     | 25 Iron, 20 Stone, 10 Wood | Crude Oil                         | 8 units     |
  | Refinery    | 8 x 8     | 40 Iron, 30 Stone, 20 Wood |                                   |             |

  The storage buildings (what each adds is in resources.md):

  | Type | Footprint | Cost | Adds |
  |---|---|---|---|
  | HQ | 10 x 16 | free, placed by the world | every per-type resource's HQ base, and 150 Cargo |
  | Silo | 6 x 6 | 30 Wood | its chosen Bulk resource's Silo step |
  | Stockyard | 6 x 6 | 40 Wood, 20 Iron | every Bulk resource's class step |
  | Tank Farm | 6 x 6 | 30 Iron, 20 Stone | every Fluid resource's class step |
  | Warehouse | 6 x 6 | 40 Wood, 30 Stone | 200 Cargo |
  | Vault | 6 x 6 | 40 Steel, 40 Stone | every Secure resource's class step |

  The Oil Well's short radius means it sits beside its seep.
- **Costs** lean lightly on the real world: a building costs what most of it is made of (a Lumber
  Camp is wood, a Smelter is a stone furnace), not every material it would really need. The
  intended path is a Lumber Camp from hand-gathered Wood, a Mine from hand-gathered Stone, a
  Smelter from the Mine's Stone, then the oil chain from the Smelter's Iron. Copper Ore and Coal
  are in no cost yet.
- **Speed**: a level 1 building is the base, 100% (`BuildingDef.BaseSpeed` 1). The player gathers
  by hand at +33% (`Simulation.HandGatherSpeed`, 4/3), so a level 1 extractor is slower than the
  player; its benefit is that it works unattended. The Mine and Lumber Camp families take twice a
  deposit's gather time (`BuildingDef.GatherTimeFactor` 2), so a level 1 Mine or Lumber Camp gathers
  at 3/8 of the player's pace, and three together still fall short of the player. A building's speed
  is a sum of parts over that base (Capacity, below).

- A `Recipe` has inputs, outputs (each a `ResourceAmount`), and a cycle time. Recipes are defined
  centrally:
  - Extractors (Mine, Sand Pit, Lumber Camp, Oil Well): no recipe; each takes one unit at a time
    at its time per unit over its speed (`BuildingDef.UnitSeconds`: the deposit's gather time times
    its gather-time factor). At 100%: Sand 4 s at the Sand Pit and Crude Oil 4 s at the Oil Well
    (factor 1); Wood 8 s at the Lumber Camp, and Stone and Coal 12 s, Iron Ore and Copper Ore 16 s
    at the Mine (factor 2).
  - Smelter: 1 Iron Ore to 1 Iron, or 1 Copper Ore to 1 Copper, cycle 16 s (burns fuel).
  - Refinery: 1 Crude Oil to 1 Kerosene, cycle 8 s (Rocket Fuel is made from it in the Fuel Plant).
  - Glassworks: 2 Sand to 1 Glass, cycle 12 s (burns fuel).
  - Charcoal Kiln: 2 Wood to 3 Charcoal, cycle 15 s (no fuel slot: part of the wood burns).
  One Mine on Iron Ore keeps one Smelter busy, and one Oil Well two Refineries.
  These are placeholders until the production chain toward a ship (Steel Mill, ship parts; see
  docs/game-plan.md) is built.

### At a glance

Every building in `BuildingType` order: what it costs to build and what it needs to run, in one
place for balancing. The sections below hold the rules; this table only gathers their numbers
from `BuildingDefs` and `Recipes`. `BuildingTableTests` rebuilds it from them and fails when this
copy differs, printing the table as it should read, so a change to a cost, draw, or recipe
updates its row here in the same change. **Draws** and **Supplies** are capacity per second while online and switched
on (Power, Water); **Burns** is fuel taken from storage; **Makes**
lists each recipe as inputs → outputs (cycle time), an extractor's deposits, work radius, speed, and
any gather-time factor (its rate is the deposit's gather time times the factor, over that speed), a
collector's rate, and any other role.
Recipes marked "(capacity only)" use only the Water they draw.

| Building | Tier | Size | Build cost | Draws | Supplies | Burns | Makes |
|---|---|---|---|---|---|---|---|
| Mine | 1 | 6 x 6 | 25 Wood, 15 Stone |  |  |  | works Iron Ore, Copper Ore, Coal, Stone, Bauxite, Quartz, Limestone, Sulfur, Titanium Ore (radius 14, speed 1, gather time x2) |
| Drill Rig | 2 | 6 x 6 | 25 Wood, 20 Stone, 30 Iron | 10 Power |  |  | works Iron Ore, Copper Ore, Coal, Stone, Bauxite, Quartz, Limestone, Sulfur, Titanium Ore, Rare Earths, Uranium Ore, Crystals (radius 18, speed 1.75, gather time x2) |
| Deep Mine | 3 | 6 x 6 | 25 Wood, 20 Stone, 30 Iron, 60 Steel, 30 Concrete | 20 Power |  |  | works Iron Ore, Copper Ore, Coal, Stone, Bauxite, Quartz, Limestone, Sulfur, Titanium Ore, Rare Earths, Uranium Ore, Crystals (radius 18, speed 2.15, gather time x2)<br>with no live field in range, 1 unit every 20 s from a worked-out Iron Ore, Copper Ore, Bauxite, Titanium Ore, Quartz, or Limestone cell or a motherlode beside it |
| Sand Pit | 1 | 6 x 6 | 20 Wood, 10 Stone |  |  |  | works Sand (radius 14, speed 1) |
| Lumber Camp | 1 | 6 x 6 | 10 Wood |  |  |  | works Wood (radius 14, speed 1, gather time x2) |
| Lumber Mill | 2 | 6 x 6 | 30 Wood, 20 Iron | 5 Power |  |  | works Wood (radius 18, speed 1.75, gather time x2) |
| Advanced Lumber Mill | 3 | 6 x 6 | 40 Wood, 20 Iron, 30 Steel | 10 Power |  |  | works Wood (radius 18, speed 2.15, gather time x2) |
| Smelter | 1 | 8 x 8 | 40 Stone, 15 Wood |  |  | fuel: Coal, Charcoal, Wood | 1 Iron Ore → 1 Iron (16 s)<br>1 Copper Ore → 1 Copper (16 s) |
| Steel Mill | 2 | 8 x 8 | 60 Stone, 15 Wood, 40 Iron | 15 Power |  |  | 1 Iron Ore → 1 Iron (16 s)<br>1 Copper Ore → 1 Copper (16 s)<br>2 Iron + 1 Coal or Charcoal + 1 Limestone → 1 Steel (20 s) |
| Electric Smelter | 2 | 8 x 8 | 60 Stone, 15 Wood, 40 Iron, 50 Steel, 20 Copper | 30 Power |  |  | 1 Iron Ore → 1 Iron (16 s)<br>1 Copper Ore → 1 Copper (16 s)<br>2 Iron + 1 Coal or Charcoal + 1 Limestone → 1 Steel (20 s)<br>2 Bauxite → 1 Aluminum (20 s)<br>1 Quartz + 1 Coal or Charcoal → 1 Silicon (15 s)<br>2 Titanium Ore → 1 Titanium (20 s) |
| Refinery | 2 | 8 x 8 | 40 Iron, 30 Stone, 20 Wood | 20 Power, 2 Water |  |  | 1 Crude Oil → 1 Kerosene (8 s) |
| Oil Well | 2 | 6 x 6 | 25 Iron, 20 Stone, 10 Wood |  |  |  | works Crude Oil (radius 8, speed 1) |
| Oil Rig | 2 | 6 x 6 | 25 Iron, 20 Stone, 10 Wood, 30 Steel | 10 Power |  |  | works Crude Oil (radius 8, speed 1.75) |
| Deep Well | 3 | 6 x 6 | 25 Iron, 20 Stone, 10 Wood, 50 Steel, 30 Concrete | 15 Power |  |  | works Crude Oil (radius 8, speed 2.15)<br>with no live field in range, 1 Crude Oil every 26.67 s from a worked-out oil cell or Salt Dome beside it |
| HQ | 1 | 10 x 16 | placed by the world |  |  |  | network anchor: covers 80, 4 hub slots within 180 units<br>raises storage limits |
| Silo | 1 | 6 x 6 | 30 Wood |  |  |  | raises storage limits |
| Stockyard | 1 | 6 x 6 | 40 Wood, 20 Iron |  |  |  | raises storage limits |
| Tank Farm | 2 | 6 x 6 | 30 Iron, 20 Stone |  |  |  | raises storage limits |
| Warehouse | 1 | 6 x 6 | 40 Wood, 30 Stone |  |  |  | raises storage limits |
| Vault | 2 | 6 x 6 | 40 Steel, 40 Stone |  |  |  | raises storage limits |
| Small Hub | 1 | 4 x 4 | 60 Stone, 40 Lumber |  |  |  | network hub: covers 32 |
| Medium Hub | 3 | 4 x 4 | 100 Stone, 65 Lumber, 10 Steel |  |  |  | network hub: covers 44 |
| Large Hub | 4 | 4 x 4 | 150 Stone, 95 Lumber, 30 Steel, 10 Copper |  |  |  | network hub: covers 56 |
| Relay | 2 | 4 x 4 | 5 Wood, 10 Stone, 5 Iron |  |  |  | network relay: covers 4.5, links 180 units |
| Water Wheel | 1 | 6 x 6 | 40 Wood, 20 Stone |  | 10 Power |  |  |
| Burner Generator | 1 | 6 x 6 | 60 Stone, 40 Iron |  | 35 Power | fuel: Coal, Charcoal, Wood |  |
| Water Pump | 1 | 6 x 6 | 20 Wood, 10 Stone |  | 4 Water |  |  |
| Pumping Station | 2 | 6 x 6 | 20 Wood, 20 Stone, 30 Iron, 10 Steel | 5 Power | 10 Water |  |  |
| Advanced Pumping Station | 3 | 6 x 6 | 20 Wood, 20 Stone, 30 Iron, 40 Steel, 20 Concrete | 10 Power | 16 Water |  |  |
| Sand Collector | 2 | 6 x 6 | 20 Lumber, 10 Stone, 10 Concrete | 5 Power |  |  | 1 Sand every 16 s, on Sand ground |
| Sand Sifter | 2 | 6 x 6 | 20 Lumber, 10 Stone, 20 Iron, 10 Steel, 10 Concrete | 10 Power |  |  | 1 Sand every 12 s, on Sand ground |
| Sand Dredge | 3 | 6 x 6 | 20 Lumber, 10 Stone, 20 Iron, 40 Steel, 20 Concrete | 15 Power |  |  | 1 Sand every 8 s, on Sand ground |
| Glassworks | 1 | 8 x 8 | 40 Stone, 20 Wood |  |  | fuel: Coal, Charcoal, Wood | 2 Sand → 1 Glass (12 s) |
| Depot | 1 | 6 x 6 | 40 Wood, 20 Stone |  |  |  | 4 truck bays |
| Forester | 2 | 6 x 6 | 30 Wood, 20 Stone | 4 Water |  |  | grows 150 Wood in 180 s, bare 30 s after cutting |
| Quarry | 2 | 6 x 6 | 40 Iron, 30 Wood | 10 Power |  |  | 1 Stone every 6 s (or Limestone beside a Highlands mountain), beside a mountain |
| Charcoal Kiln | 1 | 8 x 8 | 30 Stone, 10 Wood |  |  |  | 2 Wood → 3 Charcoal (15 s) |
| Cement Kiln | 1 | 8 x 8 | 40 Stone, 10 Wood, 20 Iron, 20 Lumber |  |  | fuel: Coal, Charcoal, Wood | 2 Wood → 3 Charcoal (15 s)<br>2 Limestone → 1 Cement (12 s) |
| Tile Kiln | 3 | 8 x 8 | 40 Stone, 10 Wood, 20 Iron, 20 Lumber, 20 Steel | 20 Power |  |  | 2 Wood → 3 Charcoal (15 s)<br>2 Limestone → 1 Cement (12 s)<br>1 Silicon + 1 Aluminum → 2 Ceramic Tile (15 s) |
| Rock Crusher | 1 | 6 x 6 | 30 Iron, 20 Stone, 20 Lumber | 5 Power |  |  | 4 Stone → 1 Sand (30 s) |
| Electrolyzer | 2 | 8 x 8 | 40 Iron, 20 Copper | 25 Power, 6 Water |  |  | (capacity only) → 1 Hydrogen (6 s)<br>(capacity only) → 1 Liquid Oxygen (6 s) |
| Fuel Plant | 2 | 8 x 8 | 40 Steel, 20 Copper | 10 Power |  |  | 1 Kerosene + 1 Hydrogen → 1 Rocket Fuel (8 s) |
| Chemical Plant | 2 | 8 x 8 | 40 Steel, 20 Copper | 15 Power, 2 Water |  |  | 2 Crude Oil → 1 Plastic (10 s)<br>1 Crude Oil + 1 Sulfur → 1 Rubber (12 s)<br>2 Plastic → 1 Carbon Fiber (15 s)<br>1 Sulfur → 2 Sulfuric Acid (8 s) |
| Fabricator | 3 | 8 x 8 | 40 Steel, 20 Copper | 20 Power |  |  | 2 Steel → 1 Hull Plate (12 s)<br>3 Steel → 1 Steel Beam (15 s)<br>2 Aluminum → 1 Aluminum Frame (12 s)<br>2 Steel + 1 Rubber → 1 Machine Parts (15 s)<br>2 Carbon Fiber + 1 Aluminum → 1 Composite Panel (20 s)<br>1 Rare Earths + 1 Iron → 2 Magnet (12 s)<br>1 Steel + 2 Copper Wire + 1 Magnet → 1 Electric Motor (15 s)<br>2 Steel + 1 Titanium → 1 Armor Plate (15 s) |
| Electronics Works | 3 | 8 x 8 | 30 Steel, 30 Copper, 10 Glass | 15 Power, 2 Water |  |  | 1 Copper → 2 Copper Wire (6 s)<br>2 Copper Wire + 1 Plastic → 1 Circuit (10 s)<br>2 Copper Wire + 1 Rubber → 2 Insulated Cable (8 s)<br>1 Lithium + 1 Copper + 1 Plastic → 1 Battery (15 s) |
| Assembly Plant | 4 | 10 x 10 | 20 Steel Beam, 20 Hull Plate, 10 Circuit | 30 Power |  |  | 4 Circuit + 2 Hull Plate + 2 Glass → 1 Control Module (40 s)<br>4 Titanium + 2 Machine Parts + 6 Ceramic Tile → 1 Thruster Assembly (45 s)<br>4 Aluminum Frame + 4 Composite Panel → 1 Fuel Tank (40 s)<br>2 Processor + 2 Circuit + 2 Insulated Cable → 1 Computer (40 s)<br>6 Ceramic Tile + 2 Composite Panel → 1 Heat Shield (40 s)<br>2 Electric Motor + 2 Machine Parts + 2 Glass → 1 Life Support Unit (45 s)<br>1 Processor + 2 Magnet + 2 Glass → 1 Sensor Array (40 s)<br>6 Steel Beam + 4 Hull Plate + 1 Control Module + 50 Wood + 50 Stone + 35 Iron → 1 Outpost Kit (90 s) |
| Shipyard | 4 | 12 x 20 | 40 Steel Beam, 20 Hull Plate, 10 Circuit | 45 Power |  |  | 4 Hull Plate + 2 Steel Beam → 1 Hull Section (60 s)<br>2 Thruster Assembly + 2 Fuel Tank + 4 Machine Parts → 1 Engine (90 s)<br>2 Hull Section + 1 Control Module + 2 Life Support Unit + 1 Sensor Array + 15 Solar Cell → 1 Station Core (120 s) |
| Sawmill | 1 | 6 x 6 | 30 Wood, 20 Stone |  |  |  | 2 Wood → 1 Lumber (8 s) |
| Concrete Mixer | 2 | 6 x 6 | 30 Iron, 20 Lumber | 5 Power, 1 Water |  |  | 1 Cement + 2 Sand → 2 Concrete (10 s) |
| Brine Well | 2 | 6 x 6 | 30 Steel, 20 Concrete | 15 Power, 1 Water |  |  | (capacity only) → 1 Lithium (10 s) |
| Semiconductor Fab | 3 | 10 x 10 | 40 Steel, 30 Concrete, 20 Glass | 25 Power, 4 Water |  |  | 1 Silicon → 2 Silicon Wafer (10 s)<br>2 Silicon Wafer + 1 Circuit + 1 Sulfuric Acid → 1 Processor (20 s)<br>1 Silicon Wafer + 1 Glass + 2 Copper Wire → 1 Solar Cell (15 s) |
| Enrichment Plant | 4 | 10 x 10 | 40 Concrete, 20 Armor Plate, 10 Electric Motor, 10 Computer | 60 Power, 10 Water |  |  | 2 Uranium Ore + 1 Sulfuric Acid → 1 Enriched Uranium (30 s)<br>2 Enriched Uranium + 2 Steel → 1 Fuel Rod (40 s) |
| Solar Array | 3 | 8 x 8 | 20 Solar Cell, 10 Aluminum Frame, 10 Concrete |  | 50 Power (daylight) |  |  |
| Battery Bank | 3 | 6 x 6 | 20 Battery, 20 Steel, 10 Concrete |  | stores 9000 Power |  |  |
| Fission Reactor | 4 | 10 x 10 | 40 Concrete, 20 Armor Plate, 10 Heat Shield, 6 Sensor Array, 10 Computer | 30 Water | 400 Power | fuel: Fuel Rod |  |
| Research Lab | 1 | 8 x 8 | 40 Stone, 30 Wood, 30 Iron | 10 Power |  |  | research |
| Outpost | 2 | 8 x 8 | 60 Steel, 60 Iron, 80 Stone, 40 Glass |  |  |  | network anchor: covers 40, 3 hub slots within 150 units |
| Landing Pad | 1 | 8 x 8 | 40 Stone, 20 Iron |  |  |  |  |
| Cargo Launcher | 4 | 6 x 6 | 20 Steel Beam, 10 Hull Plate, 5 Circuit | 25 Power |  |  |  |

### Placement state: anchor and facing

- A `Building` has an id, type, definition, an **anchor** (its minimum-corner fine cell), a
  **facing** (North, East, South, West), an optional recipe, its worked fields and progress per type (extractors), and
  cycle state (`Crafting`, `Progress`).
- Anchor and facing are the authoritative placement. East and West swap the footprint's width and
  depth, so a 10 x 16 HQ facing East is 16 x 10. `Width`, `Depth`, and `Position` (the footprint
  center as a world point) are derived from them, not stored. Facing is kept for belt input and
  output sides later.

### Placement

- `CanPlace(type, anchorX, anchorZ, facing)` applies the standard rule: every footprint cell is in
  bounds, explored (fog of war, simulation.md), buildable (`IsBuildable`: Grass, Sand, Snow, or Rock with no blocking feature, so a
  river bank is buildable but its channel and a mountain are not; see terrain.md), unoccupied,
  and not covered by a resource field, and no unit is inside the
  footprint. The units are the player and the trucks; a unit's cell is the fine cell its position
  floors to (`CellAt`), the same point test movement collision uses, so a building can go exactly
  where the player could not walk into, and never on top of a truck. A building may be placed
  right next to a unit. No building
  may sit on a resource. The rule is the definition's `Placement`: Standard is the rule above;
  FacingWater adds that at least one of the fine cells just past the footprint's front edge
  (North is -Z, South +Z, East +X, West -X; `FacesWater`) is ShallowWater, DeepWater, or river
  channel, so a pump's intake (modeled off its front) reaches the water, and a pump in a lake's
  inside corner may face either water side; OnSand adds that every footprint cell is Sand terrain;
  OnSaltFlat (the Brine Well's) adds that every cell is SaltFlat terrain (terrain.md); and
  FacingRiver (the Water Wheel's) is FacingWater with only river channel counting, so its wheel
  turns in flowing water: lakes and other still water do not. The renewables add three
  (Renewables, below): BesideMountain (the standard rule, with a cell edge-adjacent to a mountain)
  and OpenGrassCell (the 6 x 6 footprint wraps one map cell with a one-cell ring: the map cell is
  all Grass and the ring is buildable ground). The Forester is **wrapped**:
  its anchor sits one cell before a map cell's corner on both axes (`WrappedCell`), and
  `SnapAnchor` gives the ghost that anchor for the map cell under the pointer. The deep levels place by the standard rule
  and work what is beside them (Levels, above).
- An extractor may be placed with no matching field in its work area; it idles until one is in
  range. This allows planning ahead and later lets resources be created around a building.
- **Unlocking**: a building is unlocked (`IsUnlocked(type, level)`) when it is buildable (never the
  HQ) and its tier is at or below the unlocked tier (`UnlockedTier`, research.md): tier 1 from the
  start, and each higher tier once its unlock research is complete. A level with an unlocking
  research project also needs that project complete, even a level 1 (the Sand Collector's, by
  Sand Collection); a level with none is open only at level 1 (Levels, below). A building a
  project unlocks (the Outpost and the Relay, by Outposts; `ResearchDefs.UnlockingBuilding`) needs
  that project complete. Holding a building's cost does not unlock it. A building of a locked tier
  that is already placed (from an older save) keeps working and can be destroyed, but no more can
  be placed. `CanAfford` is whether the stockpile holds the
  whole cost now.
- **Tiers**: buildings, items (resources.md), and research share four tiers, and a tier N building
  makes tier N items (the exception: the Brine Well's Lithium is raw; a level is judged by the
  recipes it adds). The player sees only "Tier 1" to "Tier 4"; the names below are for docs and
  code. Each higher tier opens with **gateways** built from the tier below; its other buildings
  may cost its own items. A leveled family's levels are listed in their own tiers.

  | Tier | Name | Buildings (and levels) |
  |---|---|---|
  | 1 | Settlement | Mine, Lumber Camp, Smelter, Glassworks, Charcoal Kiln and Cement Kiln (Kiln levels 1 and 2), Sawmill, Water Wheel, Burner Generator, Water Pump, Sand Pit, Rock Crusher, Depot, Silo, Stockyard, Warehouse, Small Hub, Research Lab (and the HQ, roads, and bridges) |
  | 2 | Industry | Gateways: Steel Mill (Smelter level 2), Refinery, Oil Well, Drill Rig (Mine level 2). Then Electric Smelter (Smelter level 3), Oil Rig (Oil Well level 2), Lumber Mill, Pumping Station, Sand Sifter (each a level 2), Sand Collector (its level 1, by Sand Collection), Tank Farm, Vault, Quarry, Forester, Concrete Mixer, Chemical Plant, Electrolyzer, Fuel Plant, Brine Well, and by the Outposts project the Outpost and Relay |
  | 3 | Components | Gateways: Fabricator, Electronics Works. Then Deep Mine, Deep Well, Advanced Lumber Mill, Advanced Pumping Station, Sand Dredge, Tile Kiln (each a level 3), Medium Hub (Small Hub level 2), Semiconductor Fab, Solar Array, Battery Bank |
  | 4 | Assembly | Gateway: Assembly Plant. Then Large Hub (Small Hub level 3), Enrichment Plant, Fission Reactor, Shipyard |
- **Levels**: eight families are one building type with three **levels** each, every level its
  own definition (`BuildingDefs.For(type, level)`; `Levels(type)` is 3 for them and 1 for every
  other type; `AllLevels()` lists each type and level). Every level of a family is 6 x 6 (8 x 8 for the Smelter and Kiln families, 4 x 4 for the Small Hub), keeps
  the family's placement rule (the Water Pump facing water, the Sand Collector on sand); an upgrade does not check placement again, and keeps
  the level below's recipes in order, adding its own after them (`Recipes.For(type, level)`), so a
  recipe index holds through an upgrade. A placed building has its `Level`, and its `Def` and
  `Recipes` are that level's. Its model is `buildings/<family>_<level>`.

  | Family | Level 1 | Level 2 | Level 3 |
  |---|---|---|---|
  | Mine | Mine (tier 1): unpowered, radius 14, 100% | Drill Rig (2): 10 Power, radius 18, +75%, adds Rare Earths, Uranium Ore, Crystals | Deep Mine (3): 20 Power, +115%, deep (below) |
  | Lumber Camp | Lumber Camp (1): radius 14, 100% | Lumber Mill (2): 5 Power, radius 18, +75% | Advanced Lumber Mill (3): 10 Power, +115% |
  | Water Pump | Water Pump (1): 4 Water | Pumping Station (2): 5 Power, 10 Water | Advanced Pumping Station (3): 10 Power, 16 Water |
  | Sand Collector | Sand Collector (2): 5 Power, 1 Sand every 16 s | Sand Sifter (2): 10 Power, every 12 s | Sand Dredge (3): 15 Power, every 8 s |
  | Oil Well | Oil Well (2): radius 8, 100% | Oil Rig (2): 10 Power, +75% | Deep Well (3): 15 Power, +115%, deep (below) |
  | Smelter | Smelter (1): burns fuel; Iron, Copper | Steel Mill (2): 15 Power, no fuel; adds Steel | Electric Smelter (2): 30 Power; adds Aluminum, Silicon, Titanium |
  | Kiln | Charcoal Kiln (1): Charcoal | Cement Kiln (1): burns fuel; adds Cement | Tile Kiln (3): 20 Power, no fuel; adds Ceramic Tile |
  | Small Hub | Small Hub (1): covers 32 | Medium Hub (3): covers 44 | Large Hub (4): covers 56 |

  Costs per level are in the At a glance table. Each level's cost includes everything the level
  below costs (a test holds this), so building a level directly costs the same as building level
  1 and upgrading: the Drill Rig is the Mine's 25 Wood and 15 Stone plus its 30 Iron and 5 Stone.
  A level above 1 is unlocked by its own research project (research.md), and so is the Sand
  Collector's level 1 (Sand Collection).
- **Upgrading** (`TryUpgrade(id)`, checked by `CanUpgrade`): a leveled building below its top level
  goes up one level in place once the next level is unlocked and storage holds its price
  (`UpgradePrice`: the next level's cost less this level's, per resource, which is exactly the
  step since each level's cost includes the one below's). It pays
  the price, takes the next level's definition and recipes, and starts building the upgrade (see
  Construction below: it stops until built, and Cancel puts it back); its id, position, facing, on/off,
  queue or hold, input choices, and buffers stay, a running cycle finishes at the new speed once
  built, and a level that burns no fuel puts out its fire (the unit burning was spent when taken).
  The network recounts its draws. `Building.Paid` keeps what it has cost in all (its level's cost when placed,
  plus each upgrade's price).
- **Deep levels** (`BuildingDef.IsDeep`: the Deep Mine and the Deep Well) are extractors that,
  with no live field in range, work a site **around** them (`DeepSiteAround`): a motherlode of a
  kind their family works (`MotherlodeDef.WorkedBy`) or a worked-out cell of one of their
  `DeepSites`, among the map cells their footprint touches or borders, a motherlode first. They
  work it at the deep rate (`ProduceSeconds`: 1 unit every 20 s for the Mine, 26.7 s for the Well,
  a motherlode by its share), as `SiteMotherlode` or `SiteDeposit`, and go back to a live field
  when one is in range. Any number of them may work the same site, so four Deep Mines, one on each
  edge, all work one worked-out cell.
- `TryPlaceBuilding(type, anchorX, anchorZ, facing, level)` is placement as the player does it (at
  level 1 by default): the spot must pass `CanPlace` and the level must be unlocked and affordable,
  and the planet must not be being scouted (a planet with no base builds only from an Outpost Kit,
  space.md). It deducts the cost, adds
  the building under construction (see Construction below), and marks every footprint cell
  occupied; a refused placement changes nothing.
  `Debug.PlaceBuilding(type, anchorX, anchorZ, facing, level, built)` places by `CanPlace` alone, free and
  whether or not unlocked, already built unless `built` is false. A building blocks player
  movement on its cells for as long as it stands, built or not.

### Construction

- **Build time** (`BuildingDef.BuildSeconds`, by the footprint's long side): 6 s for a 4 x 4 (the
  Small Hub, the Relay), 8 s for a 6 x 6, 10 s for an 8 x 8, 12 s for a 10 x 10, and 16 s for
  anything bigger (the Shipyard). The HQ is placed by the world, already built. An upgrade takes the
  new level's build time (the same footprint).
- A building under construction has the seconds left in `Building.BuildLeft` (0 once built;
  `Built`, and `BuildProgress` from 0 to 1). It counts down every step from placement, at a flat
  rate (`StepConstruction`), whatever its power, network, or on/off, and wherever the player is.
- **Under construction a building only occupies its cells.** It does not run, burn, draw or
  supply capacity, link or cover as a hub (it stays offline, and the network does not reach past
  it), raise storage limits, take or dispatch trucks, research, or launch. Its status is
  `Building` ("Under construction"), ahead of every other state.
- **Nothing can be set while it builds.** The commands that change orders, holds, recipes, input
  and output choices, fuel, the Silo's resource, trucks, and on/off return false for a building
  under construction (`BuiltById`), and `CanUpgrade` and `CanBuyTruck` are false for it.
  `TryDestroyBuilding` refuses it too: Cancel takes its place.
- **Completing** (`CompleteConstruction`) recounts the network; a new Depot's first truck arrives
  then and a new Forester plants its plot then.
- **Cancel** (`TryCancelConstruction(id)`, refund `CancelRefund`) needs no confirming and refunds
  in full: a new building goes, with its whole cost back; an upgrade goes back to the level it came
  from (`Building.UpgradingFrom`, 0 when no upgrade builds), with the upgrade's price back and its
  price taken off `Paid`, and works again as it did. Cancel on a built building returns false.
- **Which scene** the presentation shows (`BuildingDef.UsesCrane`): a steel frame and crane when
  the cost holds anything but Wood, Stone, or Lumber (the Relay's 5 Iron puts it under a crane),
  else scaffolding (every tier-1 building but the Relay). An upgrade shows the scene of the level it
  builds.

### Hubs and the HQ network

- The network is built of **anchors** (the HQ and Outposts), **hubs** (the Small Hub family), and
  **Relays**; together they are the network buildings. Radii are in world units (one fine cell),
  from the building's footprint center:

  | | Footprint | Cost | Coverage | Hub reach | Hub slots | Link |
  |---|---|---|---|---|---|---|
  | HQ | 10 x 16 | placed by the world | 80 | 180 | 4 | |
  | Outpost | 8 x 8 | 60 Steel, 60 Iron, 80 Stone, 40 Glass | 40 | 150 | 3 | |
  | Small Hub | 4 x 4 | 60 Stone, 40 Lumber | 32 | | | |
  | Medium Hub (level 2) | 4 x 4 | 100 Stone, 65 Lumber, 10 Steel | 44 | | | |
  | Large Hub (level 3) | 4 x 4 | 150 Stone, 95 Lumber, 30 Steel, 10 Copper | 56 | | | |
  | Relay | 4 x 4 | 5 Wood, 10 Stone, 5 Iron | 4.5 | | | 180 |

  A hub level's cost is its total; upgrading pays the difference (Levels). The Outpost and the
  Relay are tier 2, unlocked by the Outposts project; Medium and Large Hubs come from the Medium
  Hubs and Large Hubs projects (research.md). With Small Hubs the HQ's home area reaches about
  210 units from its center (180 + 32), and about 235 with Large Hubs. The farthest Small Hub
  leaves a gap of about 68 units between its coverage and the HQ's (78 at an Outpost), so a ring of
  far hubs is islands, not a solid area.

- **Links.** Relays link to anchors and to other Relays when the distance between centers is at
  most the larger link radius (anchors have none, so 180). Anchors never link to each other, and
  Relays never link hubs: an Outpost reaches the HQ only through Relays, however close it stands.
  The anchors and Relays joined to the HQ, directly or through others, are online
  (`RelayLinks`); an Outpost whose chain does not reach the HQ is offline, with its hubs and all
  they cover.
- **Hub slots.** A hub links only to an anchor whose hub reach holds its center, and takes one of
  that anchor's slots: its own `HubSlots` plus every completed network project's (`SlotsOf`;
  Network Expansion I and II add 2 each). Hubs are taken in id order (the order they were placed),
  each joining the nearest online anchor in reach with a free slot (`HubsOf(anchor)` lists them);
  one that finds none is offline. A hub under construction holds its slot. Relays take no slot.
  Placing a hub where no anchor in reach has a free slot is refused (`NoHubSlotFor`), and
  `WouldJoin(type, anchor, facing)` names the anchor a hub placed there would join.
- A building is **online** (`Building.Online`) when it is an online network building or an online
  anchor or hub **covers** it: the nearest point of its footprint (`DistanceToFootprint`) is
  within the coverage radius, the same measure as an extractor's work radius. Network buildings
  come online only by linking or by their slot, never by coverage. Each building's `Anchor` is
  the anchor it belongs to (a hub's own, or for a covered building the nearest anchor among those
  covering it and the anchors of the hubs covering it); `LinkedFrom` and `RelayHops` record how a
  Relay or Outpost reached the HQ. None of these is saved.
- A hub whose upgrade builds keeps its old level's coverage (`CoverageOf`), so upgrading never
  takes its area offline.
- **Network buildings cannot be switched off**: `SetBuildingEnabled` refuses them, and one switched
  off in an older save is switched back on when it loads. To take one out, the player destroys it;
  an Outpost's hubs then move to another anchor in reach with room, or go offline.
- `RecomputeNetwork` runs when a building is added, removed, finishes building, or switched on or
  off, and when a network project completes: the flood fill over anchors and Relays from the HQ,
  then hub slots, then coverage. Nothing is computed per tick. `NetworkLinks()` lists every link
  (each hub to its anchor, each Relay or Outpost to what reached it), `LinkedHubs(building)` one
  building's, `NetworkProblem(building)` why it is offline, and `WouldBeOnline(type, anchor,
  facing)` whether a building placed there would be online (for the placement ghost).
- Storage buildings count toward limits only while online (resources.md).

### Capacity

- **Capacity** (`CapacityType`: Power and Water, in that order) is supplied by providers and
  reserved by consumers while they are switched on; it is never stored. Each tick, before
  buildings work (`StepCapacity`): every switched-on fuel-burning provider burns (a Burner
  Generator burns whenever it is on, with or without demand, online or not; switching it off is how
  fuel is saved); then for each type in order, **supply** is what every online, switched-on
  provider that runs supplies (a Burner Generator only while a unit burns), times that provider's
  own speed (below), and **demand** is what every online, switched-on consumer draws, working or
  not, so a blackout cannot flap. `Capacity(type)` reads a type's `CapacityReading` (supply,
  demand, speed, state).
- **Overload** is demand over supply less 1. The state (`CapacityState`, from `StateFor`) is
  Normal at or under supply, Brownout up to `BrownoutLimit` (25%) over, and Blackout past it or
  with demand and no supply. The type's speed is 1 when Normal, `BrownoutSpeed` (0.75) in a
  Brownout however far over, 0 in a Blackout. A processor with an empty crafting
  queue is a consumer like any other: it draws while switched on, idle or not.
- A building's speed (`WorkSpeed`) is the total of its **speed parts** (`SpeedPartsOf`, a
  `SpeedParts`): parts added to the 100% base, then a shortage multiplying the sum,
  `(1 + level + research + fuel) x shortage`.
  - **Level:** an extractor working a field adds its level's speed over the base
    (`BuildingDef.Speed` less `BaseSpeed`): +75% at level 2, +115% at level 3. A Smelter's levels
    and a deep level's site add nothing.
  - **Research:** its family's process speed research (`Simulation.ResearchBonusOf`, research.md):
    +25% after a family's first step, +50% after its second, which replaces the first. Each
    family's part is worked out once and kept until a project completes, research resets, or a
    save loads.
  - **Fuel:** for a fuel-burning building that is not a provider (the Smelter, Glassworks, Kiln),
    the fuel burning now (`FuelSpeed` less 1: Coal +30%, Charcoal +15%, Wood 0; resources.md).
  - **Shortage:** the slowest speed of the types it draws (1 when it draws none), and 0 offline.
  So a Drill Rig with Better Mining I works at 200%, and at 150% in a brownout. A provider
  supplies the same on any fuel. Burn time
  runs on game time whatever the speed, so a better fuel both lasts longer and makes more per unit. A consumer's extractor progress and processor cycle advance at their speed
  times it; at 0 they do not start or advance. A provider that draws capacity supplies times its
  speed: a Pumping Station in a power brownout supplies 7.5 Water, and none in a power
  blackout, so a power shortage cascades into a water shortage. The order (a provider's draws come
  before what it supplies) makes that speed this tick's.

| Provider | Footprint | Cost | Supplies | Draws | Placement |
|---|---|---|---|---|---|
| Water Wheel | 6 x 6 | 40 Wood, 20 Stone | 10 Power |  | On the bank facing a river (below); runs whenever it stands |
| Burner Generator | 6 x 6 | 60 Stone, 40 Iron | 35 Power |  | Standard; burns fuel whenever switched on |
| Water Pump (level 1) | 6 x 6 | 20 Wood, 10 Stone | 4 Water |  | FacingWater |
| Pumping Station (level 2) | 6 x 6 | 20 Wood, 20 Stone, 30 Iron, 10 Steel | 10 Water | 5 Power | FacingWater |
| Advanced Pumping Station (level 3) | 6 x 6 | 20 Wood, 20 Stone, 30 Iron, 40 Steel, 20 Concrete | 16 Water | 10 Power | FacingWater |

| Consumer | Footprint | Cost | Draws | Speed | Works | Buffer |
|---|---|---|---|---|---|---|
| Lumber Mill (Lumber Camp level 2) | 6 x 6 | 30 Wood, 20 Iron | 5 Power | +75% | Wood, radius 18 | 40 |
| Drill Rig (Mine level 2) | 6 x 6 | 25 Wood, 20 Stone, 30 Iron | 10 Power | +75% | the Mine's deposits and Rare Earths, Uranium Ore, Crystals, radius 18 | 40 |
| Refinery | 8 x 8 | as above | 20 Power, 2 Water (its cooling) |  |  |  |

- Early power is small on purpose: Water Wheels and Burner Generators keep a starting base going,
  while the heavy makers (40 to 80 Power each) push a growing base toward the later power
  buildings (Solar Arrays, Battery Banks, the Fission Reactor).
- The small providers and the Glassworks are tier 1; the Pumping Station, Lumber Mill, Drill Rig,
  and Refinery tier 2. A Pumping Station is four Pumps' worth for some Power.
- **The Glassworks** is a furnace: it burns fuel like the Smelter (Coal, Charcoal, or Wood, Best by
  default) and needs no power. It takes 2 Sand from storage each cycle and waits ("Waiting for
  Sand") without it. Its Glass goes to the Cargo pool. It queues (its fuel and the Cargo pool are
  worth guarding).

- **The Water Wheel's placement** (FacingRiver, Placement above): it stands on the bank by the
  standard rule, in any facing, with river channel just past its front edge, where its side wheel
  turns. Lakes, ShallowWater, and DeepWater do not count. A Water Wheel from an older save that
  stood across a river (the earlier rule) is removed when the save loads, and its whole cost
  (`Paid`, not the half a destroy returns) goes to the stockpile; the load then tells the player
  once (`SimEventKind.BuildingsRemoved`, with the count; presentation.md).

### Trucks

- **The Depot** (6 x 6, 40 Wood and 20 Stone, tier 1) holds up to 4 trucks (`TruckSlots`), parked
  in bays across the apron at its front (`BayPosition`), nose out. A new Depot comes with 1;
  `TryBuyTruck` buys another into the next free bay for `TruckDefs.Cost` (15 Iron, 10 Wood) while
  a bay is free (`CanBuyTruck`). `TrySellTruck` sells one (`TruckToSell`: a parked truck before
  one out on a trip, the highest bay first) for what `RefundOf` gives: half a bought truck's cost,
  rounded up (8 Iron, 5 Wood; the truck the Depot came with gives nothing), and any load it
  carries, in full. A Depot may sell every truck and buy again. It draws nothing, but its trucks take work only while it is
  **online**: offline it is idle "Offline: trucks stay parked".
- **A truck** (`Truck`, in `Trucks`) carries one resource at a time, up to `TruckDefs.Capacity`
  (20), at `TruckDefs.Speed` (3 units per second, half the player's 6; 4.5 on a road) times the
  terrain speed under it, and loads and unloads at `TruckDefs.LoadSecondsPerUnit` (0.25 s a unit:
  5 s for a full load). Trucks occupy no cells and pass through the player and each other, but
  nothing can be placed on the cell a truck stands on (the placement rule above).
- **Balance:** one truck nearly keeps up with four level 1 Mines on Stone (12 s a unit) 40 units
  from the HQ (about 94%) and falls behind six (about 79%). Unloading on the HQ's pad costs a little
  when the pad faces away from the collectors (two trucks deliver about 92% of eight Mines 40 out on
  the empty map, whose HQ faces its pad away from them). Upgrades that raise the
  capacity are partly offset by the time each unit takes to load. `TruckBalanceTests` measures it.
- **Room:** a truck's room for a resource is storage's room (`RoomFor`) less what every other
  loaded truck is carrying of it to a drop-off (`ToHq` or `Unloading`). A truck's load from a
  collector (`LoadFor`) is the resource giving the biggest load, in whole units up to its capacity
  and that room (the most-held on a tie), or none when storage can take none of what it holds.
- **Each tick, after buildings** (`StepTrucks`), a truck steps through its trip
  (`TruckState`):
  - **Parked** or **ToDepot** (heading home): while its Depot is switched on and online, it
    **dispatches**:
    among online collectors (`IsCollector`: extractors and the Quarry, Deep Well, and Deep Mine)
    whose load is at least `TruckDefs.DispatchAt` (10), or at least 1 when the
    buffer is full (any one resource at its limit), that no truck targets (`TruckFor`) and that it has not found unreachable (or
    found so with nothing explored since, or less than `UnreachableRetrySeconds`, 5, ago), it
    takes the one with the biggest load, nearest on a tie, and the first a path reaches. It
    skips a collector of another anchor that has an online Depot of its own, so the HQ's Depot
    hauls a new Outpost's collectors only until the Outpost has a Depot. A
    collector full of what storage cannot take is no job; it stays full until room appears.
  - **ToCollector:** it drives beside the collector; if the collector is destroyed, goes offline,
    or its buffer falls under 1 unit first, it drops the job and heads home (dispatching again on
    the way).
  - **Loading** (0.25 s for each unit of its load on arrival): then it takes its load as it
    stands then and drives to its drop-off's pad (**ToHq**, named for the HQ but used for any
    drop-off; saves store the name). The drop-off (`Truck.DropOff`, saved) is its Depot's anchor
    (`DropOffOf(depot)`: the anchor the Depot belongs to, the HQ or an Outpost), or the nearest
    online anchor when the Depot has none. A collector that goes offline while it loads
    sends it home empty (the load is taken only at the end). With nothing left to take it heads home; with
    no path to the drop-off it takes nothing and counts the collector unreachable. A truck whose
    drop-off is destroyed or goes offline on the way turns to its Depot's drop-off, or the nearest
    online anchor (`Redirect`), so a load is never lost; an older save's trucks deliver to the HQ.
  - **At the pad** (each anchor has one, `PadOf(anchor)`, `PadOffset` in front of its center:
    6.6 for the HQ, 2.6 for an Outpost; `HqPad`, `PadHolder`, and `PadQueue` are the HQ's): a
    truck drives to the pad's front (2 units further out, just outside the HQ) and joins the line
    there (**WaitingForPad**, its place in line kept in its `Timer`). One truck holds the pad at a
    time per pad (`PadHolderOf`: backing on, unloading on it, or pulling off). The next in line, when the pad
    is free, drives up to the front, turns its tail to the entrance, and backs on at half speed
    (**BackingOnPad**); it unloads on the pad with its bed to the hall, then drives off nose first
    to the front (**LeavingPad**) and heads home. The others wait in a line out from the front,
    1.8 units apart, facing the anchor, moving up as it shortens (`PadQueueOf`). The pad moves are
    straight runs over the HQ's forecourt, so paths never enter the HQ. With no path to the pad's
    front (a building on it), a truck unloads beside the HQ as before.
  - **Unloading** (0.25 s a unit): it puts the whole load into the stockpile, even past the limit
    when room it counted on was taken on the way (the player collecting by hand, a store
    destroyed), as a destroy refund does, so a truck never waits at the HQ. Empty, it heads home.
    (**WaitingForRoom** is only in older saves, where a truck waited for room; it unloads at once.)
  - **ToDepot:** on arrival it parks in its bay, facing out.
- A switched-off or offline Depot's trucks finish the trip they are on, then park; they dispatch
  again when it is switched back on and online.
- **Destroying a Depot** removes its trucks; its refund (`DestroyRefund`) adds each truck's
  `RefundOf`, as selling it would.
- `NoTruckCanReach(collector)` is true when every truck's last search for it found no path. The
  unreachable set keeps when each search failed and how much was explored then: a truck searches
  for that collector again only once more ground has been explored since and
  `UnreachableRetrySeconds` (5 game seconds, on the trucks' own clock of seconds stepped since the
  world was made or loaded) have passed. So exploring, which reveals ground about 1.5 times a
  second while the player walks into the fog, sends a truck searching again at most every 5
  seconds, and with nothing explored it never searches again. A search that finds a path removes
  the entry. The whole set clears at once when a building is placed or removed, when roads or
  bridges change, and when a field is used up and removed (its cells become walkable). A loaded
  entry is searched again once, after a delay.

### Paths

- Trucks and the player path in the sim (`FindPathBeside`, `FindPathTo`, and the player's walk,
  player.md), searched by the planet's `WalkGraph` (`Planets/Paths`, see simulation.md): A* over
  fine cells in 8 directions
  without cutting corners, each step costing its length over the terrain speed of the cell it
  enters (`CellSpeed`: a road or bridge's 1.5, else the terrain's, so Mud and Sand cost more, a
  path goes round them when that is cheaper, and takes a road where it saves time; the estimate is
  the octile distance over the fastest step's speed, the road speed while any road or bridge
  exists and else 1, so it never overestimates and paths stay the cheapest). Each search keeps
  one table entry per cell it touches (passability and speed worked out once, cost, and where it
  came from), reused between searches. Bridge cells are walkable, so a
  path crosses water only on a bridge. A cell is
  passable when it is walkable (`IsWalkable`), explored, and its chunk already exists (a search
  never generates the world), for trucks and the player alike, so a truck never drives through
  fog; a truck's own Depot's apron (the front half of its footprint, where the
  bays are) is passable to it, so it can leave and reach its bay; the shed behind is not, so it
  drives round. "Beside" a building is a cell sharing an
  edge with its footprint. A search gives up as unreachable after 60,000 cells; the player's
  search then (or when its goal cannot be reached) gives the path to the cell it found nearest the
  goal. `FindPathBeside` and `FindPathTo` first compare walk regions (player.md): the regions of
  the start cell (or, when it has none, as on a Depot's apron, of the walkable cells within 2 of
  it) against those of the goal (the cells beside the building, or the goal cell or those within 2
  of it). When both sides have regions and share none, there is no path and no search runs.
- **Long trips** (`PathTiles`, with the legs in `WalkGraph`). The world is cut into tiles of 8 by 8 map cells, each
  labelling its walkable cells (the player's passability) into pieces, the parts that join inside
  the tile (4-connected); pieces of neighbouring tiles sharing a border edge are joined. A tile is
  relabelled, when next read, after any change inside it that walk regions hear of; a reset or
  load drops all tiles; they are never saved. The goal's pieces are worked out only when the
  first search fails. When a search (a truck's, or any of the player's
  walk searches) ends without reaching its goal and its start and goal lie on pieces, an A* over
  pieces (piece centres, each step its length times the pieces' mean cell cost) finds a route,
  and the route is refined 3 pieces at a time: each leg a search confined to those pieces and
  their neighbours, toward the piece 3 steps on, the last to the real goal. The legs join into the
  path. With no route, or a leg that fails, the first search's result stands. So a trip of any
  length whose ends are joined arrives; its path is about 2% to 3% longer than the cheapest, while
  a trip the first search finishes keeps its exact path.
- A path is the list of cell centers to drive through. A truck searches only on dispatch, on
  leaving a collector or the HQ, and when the next cell of its path has become impassable (a
  building placed on it), when it searches again for the same end; a collector it then cannot
  reach is dropped and counted unreachable. A truck walled in by buildings never waits: with a
  load and no way to the HQ it jumps to the pad's front and joins the line to unload, and empty
  with no way home it jumps to its bay and parks.

### Recipes and refining

- `Recipes.For(type)` lists a processor's recipes, the default first (an empty list for anything
  else); every recipe has one output, named for it in a picker (`Recipe.Name`). A building runs one
  at a time (`RecipeIndex`, `Building.Recipe`).
- **The crafting queue.** Every processor but the three that make from nothing and burn no fuel
  (the Electrolyzer and the Brine Well) crafts from a queue (`Building.Queues`,
  `Building.Queue`): an ordered list of orders (`CraftOrder`: a recipe and the items still to make).
  It crafts the first order's recipe; each finished cycle takes the recipe's output off that
  order, and an order at 0 leaves the queue for the next. With the queue empty it starts no cycle
  and is idle "Queue empty". The first order waits for its inputs even when a later one's are at
  hand.
  - `QueueCraft(id, recipe, count)` adds an order of a count in items, rounded up to whole cycles
    (`WholeCycles`: 5 Copper Wire, two to a cycle, is 6). When the last order is the same recipe
    it grows instead, so 5 Iron, 5 Copper, then 5 Iron is three orders, but 5 Iron then 3 Iron is
    one of 8. A queue holds at most `MaxQueue` (4) orders; a new order beyond that is refused.
  - `CancelCraft(id, index)` removes an order. Removing the first while its cycle runs stops the
    cycle and returns what it took to storage, past limits.
  - A new processor, and one in a save from before the queue, starts with an empty queue (a cycle
    loaded running finishes and delivers first).
  - **Hold mode.** A queueing processor can instead hold a stock (`Building.Hold`, a `HoldOrder`:
    a recipe and a target in items of its output). `SetHold(id, recipe, target)` empties the
    queue; coming from Queue mode, a running cycle of another recipe stops and returns what it took,
    while in Hold already a running cycle of the old recipe finishes first. In Hold it starts a
    cycle (inputs at hand, as for an order) whenever storage holds less of the output than the
    target (the stockpile; buffers do not count); a started cycle always finishes, so stock can end
    up to a cycle's output over. At or over the target it starts nothing and is idle "Holding: 50
    Iron", online and drawing its capacity like any idle processor (an idle fuel burner takes no
    new fuel). `ClearHold(id)` returns it to Queue mode with an empty queue; a running cycle
    finishes and delivers. `DefaultHoldTarget` is what storage holds of the output, and at least
    one cycle's output (`PerCycle`). The three that run without a queue, and extractors, have no
    Hold mode. The recipe changes only between orders, so
    `SetRecipe` and `PendingRecipe` are for the three that run without a queue: `SetRecipe`
    changes their recipe at once between cycles, or, during a cycle, when it finishes.
- **Recipes behind research:** a recipe a research project unlocks (`ResearchDef.UnlocksRecipes`,
  research.md; today the Assembly Plant's Outpost Kit, behind Outpost Kits) runs only once that
  project is complete on the planet (`IsRecipeUnlocked`): `QueueCraft`, `SetHold`, and `SetRecipe`
  refuse it until then.
- **Alternative inputs:** a recipe input may be filled by any of several types in the same amount
  (`Recipe.Alternatives`, `OptionsFor`; Steel's and Silicon's carbon is Coal or Charcoal).
  `SetInputChoice(id, recipe, input, type)` picks one for one of the building's recipes
  (`Building.InputChoices`, by recipe and input, so it holds while the queue moves between
  recipes) or clears it for **Auto**, which takes the
  one most at hand (`AtHand`: what storage holds, when online), the first on a tie
  (`ChosenInput`, `ResolvedInputs`). A cycle records what it took (`CycleInputs`), refunded if the
  building is destroyed mid-cycle. A building waiting on an Auto input names all of them ("Waiting
  for Coal or Charcoal"); on a chosen one, that one.

| Building | Footprint | Cost | Draws | Recipes (inputs to 1 output, cycle) |
|---|---|---|---|---|
| Steel Mill (Smelter level 2) | 8 x 8 | 60 Stone, 15 Wood, 40 Iron | 15 Power | Iron and Copper as the Smelter; Steel: 2 Iron, 1 Coal or Charcoal, 1 Limestone, 20 s |
| Electrolyzer | 8 x 8 | 40 Iron, 20 Copper | 25 Power, 6 Water | Hydrogen: no inputs, 6 s; Liquid Oxygen: no inputs, 6 s |
| Fuel Plant | 8 x 8 | 40 Steel, 20 Copper | 10 Power | Rocket Fuel: 1 Kerosene, 1 Hydrogen, 8 s |
| Chemical Plant | 8 x 8 | 40 Steel, 20 Copper | 15 Power, 2 Water | Plastic: 2 Crude Oil, 10 s; Rubber: 1 Crude Oil, 1 Sulfur, 12 s; Carbon Fiber: 2 Plastic, 15 s |
| Electric Smelter (Smelter level 3) | 8 x 8 | 60 Stone, 15 Wood, 40 Iron, 50 Steel, 20 Copper | 30 Power | the Steel Mill's; Aluminum: 2 Bauxite, 20 s; Silicon: 1 Quartz, 1 Coal or Charcoal, 15 s; Titanium: 2 Titanium Ore, 20 s |

- All six are tier 2. Steel is the gate:
  the Steel Mill is built from Stone and Iron, the rest of the tier from Steel (the Electrolyzer
  from Iron and Copper).

**Parts.** The buildings that make the ship's parts are grouped by process, not by part: the
Fabricator forms and machines metal and composites, the Electronics Works makes wire and circuits,
the Tile Kiln fires ceramics, the Assembly Plant assembles tier 4 parts from tier 3 ones, and the
Shipyard builds the Hull Section, the Engine, and the Station Core. A recipe may make more than one unit (`Recipes.MakeMany`).

| Building | Footprint | Cost | Tier | Draws | Recipes (inputs to output, cycle) |
|---|---|---|---|---|---|
| Fabricator | 8 x 8 | 40 Steel, 20 Copper | 3 | 20 Power | Hull Plate: 2 Steel, 12 s; Steel Beam: 3 Steel, 15 s; Aluminum Frame: 2 Aluminum, 12 s; Machine Parts: 2 Steel, 1 Rubber, 15 s; Composite Panel: 2 Carbon Fiber, 1 Aluminum, 20 s |
| Electronics Works | 8 x 8 | 30 Steel, 30 Copper, 10 Glass | 3 | 15 Power, 2 Water | 2 Copper Wire: 1 Copper, 6 s; Circuit: 2 Copper Wire, 1 Plastic, 10 s |
| Tile Kiln (Kiln level 3) | 8 x 8 | 40 Stone, 10 Wood, 20 Iron, 20 Lumber, 20 Steel | 3 | 20 Power | the Cement Kiln's; 2 Ceramic Tile: 1 Silicon, 1 Aluminum, 15 s |
| Assembly Plant | 10 x 10 | 20 Steel Beam, 20 Hull Plate, 10 Circuit | 4 | 30 Power | Control Module: 4 Circuit, 2 Hull Plate, 2 Glass, 40 s; Thruster Assembly: 4 Titanium, 2 Machine Parts, 6 Ceramic Tile, 45 s; Fuel Tank: 4 Aluminum Frame, 4 Composite Panel, 40 s |
| Shipyard | 12 x 20 | 40 Steel Beam, 20 Hull Plate, 10 Circuit | 4 | 45 Power | Hull Section: 4 Hull Plate, 2 Steel Beam, 60 s; Engine: 2 Thruster Assembly, 2 Fuel Tank, 4 Machine Parts, 90 s; Station Core: 2 Hull Section, 1 Control Module, 2 Life Support Unit, 1 Sensor Array, 15 Solar Cell, 120 s |

- Each tier is built from the one before: the tier 3 gateways from Steel and Copper (and Stone,
  Glass), the Assembly Plant and Shipyard from tier 3 parts.

**Later tiers.** Every catalog item has a maker. The later tiers add recipes to buildings above,
each listed after the ones in the tables:

- Chemical Plant: 2 Sulfuric Acid: 1 Sulfur, 8 s (the plant's Water).
- Fabricator: 2 Magnet: 1 Rare Earths, 1 Iron, 12 s; Electric Motor: 1 Steel, 2 Copper Wire, 1
  Magnet, 15 s; Armor Plate: 2 Steel, 1 Titanium, 15 s.
- Electronics Works: 2 Insulated Cable: 2 Copper Wire, 1 Rubber, 8 s; Battery: 1 Lithium, 1
  Copper, 1 Plastic, 15 s.
- Assembly Plant: Computer: 2 Processor, 2 Circuit, 2 Insulated Cable, 40 s; Heat Shield: 6 Ceramic
  Tile, 2 Composite Panel, 40 s; Life Support Unit: 2 Electric Motor, 2 Machine Parts, 2 Glass,
  45 s; Sensor Array: 1 Processor, 2 Magnet, 2 Glass, 40 s.

And seven buildings, all processors:

| Building | Footprint | Cost | Tier | Draws | Recipes (inputs to output, cycle) |
|---|---|---|---|---|---|
| Sawmill | 6 x 6 | 30 Wood, 20 Stone | 1 |  | Lumber: 2 Wood, 8 s |
| Cement Kiln (Kiln level 2) | 8 x 8 | 40 Stone, 10 Wood, 20 Iron, 20 Lumber | 1 | burns fuel | Charcoal as the Charcoal Kiln; Cement: 2 Limestone, 12 s |
| Concrete Mixer | 6 x 6 | 30 Iron, 20 Lumber | 2 | 5 Power, 1 Water | 2 Concrete: 1 Cement, 2 Sand, 10 s |
| Brine Well | 6 x 6 | 30 Steel, 20 Concrete | 2 | 15 Power, 1 Water | Lithium: no inputs, 10 s |
| Semiconductor Fab | 10 x 10 | 40 Steel, 30 Concrete, 20 Glass | 3 | 25 Power, 4 Water | 2 Silicon Wafer: 1 Silicon, 10 s; Processor: 2 Silicon Wafer, 1 Circuit, 1 Sulfuric Acid, 20 s; Solar Cell: 1 Silicon Wafer, 1 Glass, 2 Copper Wire, 15 s |
| Enrichment Plant | 10 x 10 | 40 Concrete, 20 Armor Plate, 10 Electric Motor, 10 Computer | 4 | 60 Power, 10 Water | Enriched Uranium: 2 Uranium Ore, 1 Sulfuric Acid, 30 s; Fuel Rod: 2 Enriched Uranium, 2 Steel, 40 s |

- The Cement Kiln (the Kiln's level 2) burns fuel like the Glassworks (Coal, Charcoal, or Wood,
  Best by default) and needs no Power, so Cement and Concrete come early. The Brine Well stands on
  a salt flat (OnSaltFlat) and makes its Lithium from nothing, as the Electrolyzer makes its gases;
  the Electrolyzer is the only source of Liquid Oxygen.
- The new buildings' costs use the new materials: Lumber, Concrete, Electric Motors, Armor Plate,
  and Computers. The power buildings (below) take Batteries, Solar Cells, Heat Shields, Sensor
  Arrays, and Fuel Rods; Life Support Units have no consumer yet (they wait for Part B's crewed
  ships).

### Power buildings

| Building | Footprint | Cost | Tier | Supplies | Draws | Notes |
|---|---|---|---|---|---|---|
| Solar Array | 8 x 8 | 20 Solar Cell, 10 Aluminum Frame, 10 Concrete | 3 | 50 Power times the daylight |  | `Solar`; no fuel |
| Battery Bank | 6 x 6 | 20 Battery, 20 Steel, 10 Concrete | 3 | stored Power (below) |  | `StoreCapacity` 9000, `StoreRate` 50 |
| Fission Reactor | 10 x 10 | 40 Concrete, 20 Armor Plate, 10 Heat Shield, 6 Sensor Array, 10 Computer | 4 | 400 Power | 30 Water | Burns Fuel Rods (`Fuels`), whenever switched on |

- **The Solar Array** supplies 50 Power times `Simulation.Daylight` (simulation.md): 50 at midday,
  none at night (its State reads "Idle: Night: supplies nothing"), about 26 over a day on the
  starter planet. One Battery Bank per array carries that average through the day: about 7,000
  Power-seconds of daytime surplus charge it (under its 9,000, and within its 50 rate), and about
  6,500 carry a steady 25 through the night and the dim ends of the twilights.
- **Stored Power:** a Battery Bank holds `Charge` (Power-seconds, up to `StoreCapacity`) and moves at
  most `StoreRate` Power in or out. Each tick, once Power's supply and demand are summed
  (`StepStore`), a surplus charges the switched-on, online banks, emptiest first, and a shortage
  draws on them, fullest first, each up to its rate and charge; what they give counts as supply
  before the state and speed are worked out, so a bank holds a shortage at Normal until it runs dry
  or the shortage outruns the banks' rates. A bank off or offline keeps its charge. The Power
  reading carries `Stored`, `StoreCapacity` (every bank, on or not), and `StoreFlow` (positive
  charging, negative discharging). A bank reports Working online, "Offline: stores nothing"
  offline. Burner Generators still burn whenever switched on, so their surplus is what banks store.
- **The Fission Reactor** is a fuel-burning provider like the Burner Generator that burns only Fuel
  Rods (300 s each) and draws Water for its cooling; it stands anywhere. Water comes after Power in
  the order, so its Power follows last tick's Water speed: in a Water brownout at three quarters
  speed it supplies 300. Its 30 Water takes about three Advanced Pumping Stations, or eight Water
  Pumps.

### Renewables

| Building | Footprint | Cost | Tier, draws | Placement | Does |
|---|---|---|---|---|---|
| Forester | 6 x 6 | 30 Wood, 20 Stone | 2; 4 Water | OpenGrassCell | Grows a 150-Wood field on its own cell (`Plot`) |
| Quarry | 6 x 6 | 40 Iron, 30 Wood | 2; 10 Power | BesideMountain | 1 Stone (or Limestone) every 6 s; buffer 40 |
| Charcoal Kiln (Kiln level 1) | 8 x 8 | 30 Stone, 10 Wood | 1 | Standard | Its recipe above |
| Rock Crusher | 6 x 6 | 30 Iron, 20 Stone, 20 Lumber | 1; 5 Power | Standard | A processor: 1 Sand from 4 Stone every 30 s (20 s with Better Crushing) |
| Sand Collector (level 1) | 6 x 6 | 20 Lumber, 10 Stone, 10 Concrete | 2; 5 Power | OnSand | 1 Sand every 16 s; buffer 40 |
| Sand Sifter (level 2) | 6 x 6 | 20 Lumber, 10 Stone, 20 Iron, 10 Steel, 10 Concrete | 2; 10 Power | OnSand | 1 Sand every 12 s; buffer 40 |
| Sand Dredge (level 3) | 6 x 6 | 20 Lumber, 10 Stone, 20 Iron, 40 Steel, 20 Concrete | 3; 15 Power | OnSand | 1 Sand every 8 s; buffer 40 |
| Deep Well (Oil Well level 3) | 6 x 6 | 25 Iron, 20 Stone, 10 Wood, 50 Steel, 30 Concrete | 3; 15 Power | Standard | Live Crude Oil in radius 8 at +115%, else a worked-out oil cell or Salt Dome beside it, 1 Crude Oil every 26.7 s; buffer 20 |
| Deep Mine (Mine level 3) | 6 x 6 | 25 Wood, 20 Stone, 30 Iron, 60 Steel, 30 Concrete | 3; 20 Power | Standard | The Drill Rig's fields in radius 18 at +115%, else a worked-out Iron Ore, Copper Ore, Bauxite, Titanium Ore, Quartz, or Limestone cell or a motherlode beside it, 1 unit every 20 s; buffer 40 |

- **The Forester's plot:** placed, it plants a Wood field of 150 on the map cell its footprint wraps
  (`ResourceField.Owner` is the Forester, `Growing` with `GrowLeft` 180 s). Growth advances at its
  work speed while it is switched on (the slower of its Power and Water speeds, 0 offline); a
  growing field cannot be worked or harvested (`Workable`). Grown, it is an ordinary Wood field for
  Lumber Camps, Lumber Mills, and the player. When it is cut down the plot stands bare
  (`PlotWait`, 30 s at the same speed) and then plants again. Destroying the Forester removes its
  field. A Forester's field leaves no worked-out record.
- **Collectors without a field** (`ProduceSeconds` above 0: the Quarry, Deep Well, Deep Mine, and
  the Sand Collector family)
  step their progress at their work speed and deliver one unit of their output (`OutputOf`) every
  `UnitSeconds`, like an extractor: into storage when the network transfers it, else into their
  buffer; a whole unit waits while there is no room ("Storage full: Stone" or "Full: waiting for
  pickup"). `OutputChoices` lists what one may yield, the default first: the
  Quarry Stone, and Limestone too beside a Highlands mountain; a Sand Collector (OnSand) Sand; a
  building over a worked-out cell that deposit; a building on a motherlode its yields
  (resources.md). `SetOutputChoice` picks one; it takes effect on the next unit, and what is in the buffer stays.
- **On a motherlode** a building's rate is the motherlode's for the chosen yield (5 s for its
  largest share, longer in proportion for a smaller one). Its **reach** (`ReachOf`, where trucks
  stop and the player collects with E) is the whole motherlode, since nobody walks on the ring
  around it; any other building's reach is its footprint.
- A placed Deep Well or Deep Mine records its site (`SiteMotherlode` or `SiteDeposit`). Each deep
  building beside a motherlode picks its own yield, so one with four borders yields up to four
  resources at once.
- **The Rock Crusher** is a processor with one recipe, 4 Stone to 1 Sand in 30 s, run from its
  crafting queue like any other; it makes Sand anywhere, and stops when Sand's limit is full. It is
  tier 1 so that a world with no Sand nearby can still make the Glass that Steel Works takes, but
  slow and costly in Stone so Sand fields stay the better source; Better Crushing (research.md)
  brings a cycle to 20 s.

### Fuel

- **Fuels by building:** a definition lists the fuels it takes (`BuildingDef.Fuels`): Coal,
  Charcoal, and Wood (`ResourceDefs.Combustibles`) for every fire, Fuel Rods alone for the Fission
  Reactor. A burner takes, and its picker and Best offer, only its own; `SetFuelChoice` refuses any
  other.
- A fuel burner (the Burner Generator, the Smelter, the Glassworks, the Cement Kiln, the Fission
  Reactor) has a fire: the unit burning (`Burning`) and its seconds left (`BurnLeft`). When the
  fire is out it takes the next unit from storage, online only, and burns it for its burn time
  (resources.md). A unit taken is spent: switching off or destroying the building does not return
  it.
- **Fuel choice** (`FuelChoice`, `SetFuelChoice`): one fuel by name, or null for **Best**, the
  longest-burning fuel at hand (`ResourceDefs.Fuels` order), falling back when it runs out.
  `BestFuelAt` names what Best would take next.
- **The Smelter** burns fuel on top of its ore: it starts a cycle only with fuel at hand, and its
  cycle advances only while a unit burns, taking the next when one burns out mid-cycle (a 16 s
  cycle uses 0.4 Coal or 1.6 Wood). A finished cycle waiting for room burns nothing.
- **An idle queue:** a fuel-burning processor with its crafting queue empty takes no new fuel, but
  the unit already burning burns out and the rest of it is lost (a Coal with 3 s left when the last
  order finishes burns those 3 s for nothing). A cycle waiting for its inputs keeps its unit.

### Buffers

- Only collectors have an output buffer: the extractors (Mine, Lumber Camp, Oil Well; 20 units,
  40 for most higher levels) and the collectors without a field (the Quarry 40, Deep Well 20,
  Deep Mine 40). The limit is **per resource** (`BufferHasRoom`): a Mine working Iron Ore and
  Copper Ore holds up to 20 of each, and a Quarry switched to Limestone starts it at none. It keeps what hand collection and trucks take: units of a
  resource the network does not transfer (before its Material Transfer project, and Titanium Ore,
  Rare Earths, Uranium Ore, and Crystals always). A unit the network transfers goes straight into
  storage (Production, below).
- Processors, the HQ, hubs, and storage buildings have none. Processors take their inputs straight
  from storage when a cycle starts and deliver into it.
- `Building.Output` holds the amounts by type; a building keeps it when it goes offline or online.
- **Settling** (`SettleBuffers`): when a project completes, and when a save loads, every building
  gives up what it should no longer hold, into storage past the limits (as a return): a collector
  its units of every resource the network transfers, online or offline, and a processor all of an
  older save's buffered output.

### The HQ and the Silo

- **The HQ** is placed when the world is made (`ResetWorld`), facing South, so its front faces a
  player south of it: on a generated world at the generator's `HqAnchor`, centered on the spawn
  point's X and ending 3 fine cells north of it, inside the spawn's clearing with no field
  under it (see world-generation.md); on the test map at `TestMapHqAnchor` (22, 20), clear of the
  tests' clear spot; on the empty map at `EmptyMapHqAnchor` (84, 2), its north-east corner, clear
  of the area where tests and scenarios build. It cannot be switched off or destroyed, is never
  unlocked, and is not in the build menu.
- **A Silo** holds one Bulk resource (`Building.SiloResource`, Wood when placed).
  `SetSiloResource(id, type)` changes it, moving its step to the new resource at once; it refuses
  anything but a Silo and a Bulk resource.

### Production

- Each tick, every building steps. A collector (`IsCollector`) works only while **online**:
  offline it does nothing, and going offline drops the unit in hand (`Progress` back to 0, as
  switching off does), so it starts a whole unit over once online again. Its buffer keeps what it
  holds, which the player can still collect by hand (resources.md); trucks serve only online
  collectors.
- An extractor works **one field of every type** it works within its work area (distance from its
  footprint center to the field's square, at most the work radius), its `WorkedFields`: for each
  type, the field it already works while that lasts, else the nearest workable field of that type.
  Never two fields of one type at once: a Mine reaching two Iron Ore fields works the nearer, then
  the other once the first runs out. It looks again for fields only when one of its fields is worked
  out or removed, or when the world's fields change (a field added, removed, or grown, or reach
  research completing; `_fieldsVersion`).
- Each tick its speed is **split evenly** among the **active** types, those whose next unit (one
  unit, or what is left in the field) has room: storage when the network transfers the resource
  (`Transfers`, research.md), else that resource's **output buffer**, for the player's hands
  (resources.md) and trucks. With *n* active types each gains `dt × speed / n` toward its next unit
  (`FieldProgress`, seconds per type), and a type delivers a unit when its progress reaches its time
  per unit (`UnitSeconds`). A type without room holds its progress and takes no share, so with Iron
  Ore, Copper Ore, and Stone in range and Stone's storage full, the other two work at half speed
  each. A type that loses its last field in range loses its progress. `WorkShares(building)` gives
  each worked field and its share now. Several extractors may work the same field. With no field in
  range, it idles, and it takes up fields as soon as one is in range.
- A processor, like a collector, works only while **online**: offline it starts no cycle, a cycle
  it is running holds where it is (resuming once online), and only the unit already burning in a
  fire burns out. Online, when idle, it starts a cycle only when its inputs are in storage and its
  outputs fit in storage (Cargo outputs together in the pool), taking the inputs from storage. A
  finished cycle delivers into storage; when its outputs no longer fit it waits (progress holds at
  the cycle time) and delivers as soon as they do. So a processor whose output storage is full
  takes nothing.
- Storage buildings do no work each tick; they only raise limits while they stand.
- Online buildings share the one storage. Moving raw resources from collectors to storage is the
  player's hand work, then Depot trucks', until research lets online collectors deliver them into
  storage themselves (Material Transfer for Wood, Stone, Iron Ore, Copper Ore, and Coal; Advanced
  Material Transfer for Crude Oil, Bauxite, Limestone, Quartz, and Sulfur; research.md). Titanium
  Ore, Rare Earths, Uranium Ore, and Crystals always come by hand or truck.

### The Research Lab

| Building | Footprint | Cost | Tier | Draws |
|---|---|---|---|---|
| Research Lab | 8 x 8 | 40 Stone, 30 Wood, 30 Iron | 1 | 10 Power |

- It does no work of its own: while switched on and online it adds to the research speed
  (`BuildingDef.Researches`; research.md). Its State is "Idle: No research running" with no active
  project.

### Descriptions

Each buildable building has a one-line description (`BuildingDefs.DescriptionOf`, "" for the HQ)
of what it makes or gives and what it needs, shown in the build menu's tooltip (presentation.md):

  | Building | Description |
  |---|---|
  | Mine | Digs Iron Ore, Copper Ore, Coal, Stone, and other ore deposits nearby. |
  | Drill Rig (Mine level 2) | Powered Mine: digs ores plus Rare Earths, Uranium Ore, Crystals. |
  | Deep Mine (Mine level 3) | Mines on past worked-out ore and motherlodes beside it; needs Power. |
  | Lumber Camp | Cuts Wood from nearby forests. |
  | Lumber Mill (Lumber Camp level 2) | A faster, powered Lumber Camp: cuts nearby Wood; needs Power. |
  | Advanced Lumber Mill (Lumber Camp level 3) | The fastest Lumber Camp: cuts nearby Wood; needs Power. |
  | Smelter | Smelts Iron Ore or Copper Ore into Iron or Copper; burns fuel. |
  | Steel Mill (Smelter level 2) | Smelts Iron and Copper, and makes Steel; runs on Power. |
  | Electric Smelter (Smelter level 3) | Adds Aluminum, Silicon, and Titanium; needs lots of Power. |
  | Refinery | Refines Crude Oil into Kerosene; needs Power and Water. |
  | Oil Well | Pumps Crude Oil; build it right beside an oil seep. |
  | Oil Rig (Oil Well level 2) | A faster, powered Oil Well: pumps Crude Oil from a seep. |
  | Deep Well (Oil Well level 3) | Pumps on past worked-out oil and Salt Domes beside it; needs Power. |
  | Silo | Raises the storage limit of one chosen Bulk resource, such as Wood. |
  | Stockyard | Raises the Wood, Stone, ore, and other Bulk storage limits. |
  | Tank Farm | Raises the Crude Oil, Kerosene, and other Fluid storage limits. |
  | Warehouse | Adds Cargo space for Iron, Steel, parts, and other goods. |
  | Vault | Raises the Rare Earths, Uranium Ore, and other Secure storage limits. |
  | Small Hub | Extends the HQ's or an Outpost's network to buildings nearby. |
  | Relay | Links Outposts back to the HQ over a long distance. |
  | Outpost | A remote base for hubs, linked home by Relays; trucks unload at its pad. |
  | Water Wheel | Makes Power with no fuel; build it facing a river. |
  | Burner Generator | Makes lots of Power by burning Coal, Charcoal, or Wood. |
  | Water Pump | Supplies a little Water; build it facing water. |
  | Pumping Station (Water Pump level 2) | Supplies more Water facing water; needs Power. |
  | Advanced Pumping Station (Water Pump level 3) | Supplies four Pumps' worth of Water facing water; needs Power. |
  | Sand Pit | Digs Sand from a Sand field. |
  | Sand Collector | Slowly gathers Sand from desert ground; needs Power. |
  | Sand Sifter (Sand Collector level 2) | Gathers Sand faster than a Collector; needs Power. |
  | Sand Dredge (Sand Collector level 3) | Gathers Sand twice as fast as a Collector; needs Power. |
  | Glassworks | Makes Glass from Sand; burns fuel. |
  | Depot | Its trucks haul resources from collectors back to the HQ. |
  | Forester | Plants a Wood field that regrows on open grass; needs Water. |
  | Quarry | Cuts Stone (or Limestone) beside a mountain; needs Power. |
  | Charcoal Kiln | Turns Wood into Charcoal for fuel and steelmaking. |
  | Cement Kiln (Kiln level 2) | Adds Cement from Limestone; burns fuel. |
  | Tile Kiln (Kiln level 3) | Adds Ceramic Tile from Silicon and Aluminum; runs on Power. |
  | Rock Crusher | Crushes Stone into Sand; needs Power. |
  | Electrolyzer | Makes Hydrogen or Liquid Oxygen from Water; needs Power. |
  | Fuel Plant | Makes Rocket Fuel from Kerosene and Hydrogen; needs Power. |
  | Chemical Plant | Makes Plastic, Rubber, and more from Crude Oil and Sulfur; needs Power. |
  | Fabricator | Makes parts such as Hull Plate and Steel Beam from metals; needs Power. |
  | Electronics Works | Makes Copper Wire and Circuits from Copper and Plastic; needs Power. |
  | Assembly Plant | Assembles advanced parts such as Control Module and Fuel Tank. |
  | Shipyard | Builds Hull Sections, Engines, and Station Cores, and launches your ship. |
  | Landing Pad | Your ship lands here and launches from here; holds one ship. |
  | Cargo Launcher | Launches cargo up to this planet's station, or its Station Core to make one. |
  | Sawmill | Saws Wood into Lumber. |
  | Concrete Mixer | Mixes Cement and Sand into Concrete; needs Power and Water. |
  | Brine Well | Draws Lithium from desert salt flats; needs Power and Water. |
  | Semiconductor Fab | Makes Silicon Wafers, Processors, and Solar Cells; needs Power. |
  | Enrichment Plant | Turns Uranium Ore into Enriched Uranium and Fuel Rods; needs Power. |
  | Solar Array | Makes Power from sunlight, none at night; no fuel. |
  | Battery Bank | Stores spare Power and gives it back during shortages. |
  | Fission Reactor | Makes huge Power by burning Fuel Rods; needs Water to cool. |
  | Research Lab | Speeds up research; each extra lab adds more. Needs Power. |

### Switching off, status, and destroying

- `Building.Enabled` is true when placed. `SetBuildingEnabled(id, enabled)` switches a building.
  A switched-off building does nothing, and switching off drops the work in hand: progress goes
  back to 0, and a processor's running cycle ends with its inputs returned to the stockpile
  (fuel, once buildings burn it, will not be). Switched back on, it starts a whole unit or cycle
  over.
- `BuildingStatusOf(building)` gives a `BuildingStatus`: a state (`Building`, `Working`, `Idle`,
  `Off`) and, when not working, a reason. Building, first of all, reads "Under construction"; Off
  reads "Switched off". An offline extractor is idle "Offline:
  outside the network" (a powered one reads "No Power: offline" first). An extractor works while any of its
  worked types has room for its next unit (storage for a transferred resource, else its buffer);
  with no field it is idle with "No fields in range", and with no type that has room it reads the
  first worked type's reason (in its `Works` order): "Storage full: Wood" for a transferred unit
  without storage room, "Full: waiting for pickup" for a full buffer. An offline processor is idle
  "Offline: outside the network" (a powered one reads "No Power: offline" first). A processor whose
  outputs have nowhere to go, before a cycle or with a finished one waiting, is idle "Storage full:
  Iron"; otherwise it works during a cycle, else is idle "Waiting for" its missing inputs
  ("Waiting for Crude Oil").
  A queueing processor with no order and no cycle running is idle "Queue empty".
  A consumer that is offline is idle "No Power: offline" (naming the first type it draws, in
  `CapacityType` order), and in a blackout of a type it draws "Blackout: Water" (checked first). A
  fuel burner with no fuel at hand is idle "Waiting for fuel"; an offline provider is idle
  "Offline: supplies nothing". A collector without a field works until its unit has no room,
  as an extractor; a Forester always reports Working. Storage
  buildings and hubs report Working (they do no work).
- A permanent building (the HQ) cannot be switched off or destroyed: `SetBuildingEnabled` and
  `TryDestroyBuilding` return false for it. A building under construction is cancelled rather
  than destroyed (Construction above).
- `TryDestroyBuilding(id)` removes a building, frees its cells, and adds its refund
  (`DestroyRefund`) to the stockpile, even past a storage limit, together with everything in its
  buffers: half of each cost amount, rounded up (a Mine's 25 Wood and
  15 Stone return 13 Wood and 8 Stone), plus the inputs of a processor's running cycle in full.
  Fuel, once buildings burn it, will not be refunded. The refund follows the type, so a building
  placed for free through the debug tools refunds the same.
- `BuildingAt(x, z)` finds the building covering a fine cell, and `BuildingById(id)` finds one by
  id.

### Ship launch

- The ship bill, `Simulation.LaunchCost`, is 4 Hull Sections, 1 Engine, 1 Control Module, 500
  Rocket Fuel, and 200 Liquid Oxygen.
- **Landed ships.** `ShipsLanded` counts ships parked on the planet (saved; 0 in older saves). A
  landing (`LandShip`, from the session; space.md) adds one. With a ship landed the next launch is
  a relaunch (`NextLaunchIsRelaunch`) and costs only its fuel, `RelaunchCost` (500 Rocket Fuel and
  200 Liquid Oxygen); otherwise it costs the whole bill. `NextLaunchCost` is the one that applies,
  and `LaunchBillMet` is true when storage holds all of it. A save with launches but no landed
  ship (from before ships flew) has no ship to relaunch, so its next launch takes the whole bill.
- A ship launches from a Shipyard: `LaunchShipyard` is the first switched-on, online Shipyard, or
  null. `CanLaunchShip` is true when the next launch's cost is met and there is one.
  `TryLaunchShip` consumes that cost, increments `ShipsLaunched`, parks one fewer ship on a
  relaunch, and raises `ShipLaunched`. The first launch is the bot goal `launch` (bots.md).
- The player launches with the Launch ship (or Relaunch ship) button in a Shipyard's panel
  (presentation.md), enabled while that Shipyard is switched on and online and the cost is met. It
  launches through the session, which flies the ship into the home system with a full tank
  (space.md).
- **The Landing Pad** (8 x 8, tier 1, 40 Stone and 20 Iron; placeholders for tuning; no power or
  water; not a network building) holds one ship. The ship lands on a free, built pad and launches
  from the pad it stands on (`TryLaunchFromPad`, which counts the launch and raises
  `ShipLaunched`), burning 10 of the ship's own Fuel (space.md, "Fuel and hull"). While the ship stands on a
  pad, a Shipyard on that planet does not launch (`CanLaunchShip` is false; its panel says "Your
  ship stands on a Landing Pad"). The outpost kit places one beside a new planet's HQ (space.md).
  A pad's panel has the Launch ship button, enabled while the ship stands on it with 10 Fuel
  aboard ("No ship on this pad" otherwise, "Still being built", or "Needs 10 Fuel: refuel
  first"). The panel of the building the ship stands at (its pad,
  else the first built Shipyard, else the HQ; `ShipStandsAt`) has the Hold section, which moves
  goods between the ship's hold and storage (presentation.md; space.md, "The hold"). Pads saved with a ship on them are listed by id
  (`SaveData.ShipPads`).
- **The Cargo Launcher** (6 x 6, tier 4, 20 Steel Beam, 10 Hull Plate, and 5 Circuit, 25 Power;
  placeholders) sends things up to its planet's station (space.md, "Stations";
  `SimulationLauncher.cs`). Every launch takes `CargoLaunchCost` (100 Rocket Fuel and 40 Liquid
  Oxygen) from storage, whatever it carries. The planet knows its station only through
  `Simulation.Station`, an `IStationLink` the session sets (whether there is one, its free room,
  deploying one, delivering to it), so `Planets` never names `Space`; a planet without a link (a
  test's) has no station and can make none.
  - **With no station** (`HasStation` false) its only action is the core launch: `TryLaunchCargo`
    takes a Station Core and the fuel, deploys the station, and raises `StationCoreLaunched`. It
    loads nothing meanwhile.
  - **With one,** it launches cargo. Its **manifest** (`Building.Manifest`, set by `SetManifest`)
    is up to `ManifestLines` (4) lines of a carriable resource and a whole amount, merged by
    resource, together at most `PayloadCapacity` (50) Cargo of hold weight (resources.md); a
    manifest past either limit is refused, and changing it returns to storage, in full, what the
    pad holds that the new one does not want. While switched on and online it loads the manifest
    into its own pad buffer (`Building.Payload`) a line at a time, in order, taking whole units as
    storage holds them and stopping at the first line still short. `TryLaunchCargo` launches once
    the payload is loaded, the station has room for it, and the fuel is in storage: the payload
    leaves the buffer, reaches the station at once (`IStationLink.Deliver`), and `CargoLaunched`
    is raised. With **Repeat** on (`SetRepeatLaunch`, `Building.RepeatLaunch`) it launches by
    itself each tick it can. A Station Core goes up as cargo like any item.
  - `LauncherWaitOf` says what it waits for (switched off, offline, no core, no manifest, loading,
    the station full, the fuel), which is its idle reason ("No station: build a Station Core at a
    Shipyard", "Loading cargo", "Station storage full"). Destroying it refunds the payload with its
    cost. Planets pause while the player is away, so launches happen only on the planet or in its
    catch-up on landing. Bots do not build it.

### Rendering and interaction

- `BuildingViews` renders each building's model (`BuildingModels`, files in
  `src/Telaelus/assets/models/buildings/`), placed at the footprint center and turned to its facing.
  Each model is authored facing North with its front toward -Z, fills its footprint minus a 0.1
  inset per side, and carries its type's accent color: Mine (a headframe over a shaft, ore cart at
  the front, orange), Lumber Camp (a plank shed, log pile and saw bench at the front, brown),
  Smelter (a stone furnace with a chimney and a glowing mouth at the front, red), Refinery (two
  tanks joined by pipes, a control hut at the front, blue), Oil Well (a pumpjack whose horsehead
  hangs over a wellhead at the front, with a crank, a counterweight, and a small tank, yellow and
  black), HQ (a hall with a teal band and an entrance at the front, a landing pad before it, and a
  comms tower with a dish at the back, teal), Silo (a tall round silo with a conical cap and a
  ladder at the front, green), Stockyard (a fenced yard of stone, ore, and log heaps, open at the
  front, purple rails), Tank Farm (three banded tanks joined by pipes, a valve box at the front,
  cyan), Warehouse (a gabled shed with a roller door at the front and crates beside it, pink roof),
  Vault (a squat armored bunker with a round door at the front and gold hazard bands), Outpost (a smaller cousin of the HQ: a gabled hall with
  the teal band, a round landing pad at the front, crates, and a short comms tower with a dish),
  Landing Pad (a raised concrete deck with a yellow touchdown ring and cross, hazard stripes along
  two edges, a glowing light at each corner, a ramp at the front, and a booth and a fuel tank off
  the back corners; the Scout stands on it while landed there, space.md), Cargo Launcher (a
  concrete pad with a raised launch deck, a white payload pod with blue fins on a yellow ring
  between two gantry towers, a banded fuel tank at the back left, a control booth with a screen at
  the front right, blue accents, and a power pole),
  Small Hub (a short mast on a square base with a glowing hub-green ring; the Medium and Large Hub
  levels are taller, with two and three rings on a wider base), Relay (a tall lattice tower with a dish
  and the same glowing ring), Water Wheel (a stone mill house on the bank edge with a
  side wheel on a short axle out of its front wall, hanging past the front edge into the river, a
  gear box and a power pole beside it, blue roof and paddles), Burner Generator (a banded boiler with a chimney, a
  coal hopper at the front, and a yellow junction box, orange-red), Lumber Mill (a saw hall with a
  yellow powered stripe, logs feeding in at the front, and a plank stack), Drill Rig (a steel
  derrick over a drill head, an orange motor house at the front with a yellow band, an ore pile),
  Water Pump (a plank pump house with a light-blue roof, an intake pipe bending down off the front,
  and a hand-wheel valve), Pumping Station (a pump hall with two intake pipes off the front, a
  banded water tank, light blue), Sand Collector (a hopper on four legs over a sand pile with a
  chute to the front, tan), Sand Dredge (a scoop wheel over a sand pit at the front, a conveyor up
  to a hopper, a motor house, tan), Sand Pit (a shallow pit at the front left, a wooden sluice
  from a head box at the front right down to a sand heap at the back right, tan), Glassworks (a
  long works: a stone furnace with a glowing kiln
  mouth at the back, a cooling line of panes down its length under an open roof frame, and a rack
  of finished panes at the front, pale cyan), Depot (a garage across the back half with two roller
  doors and a fuel pump between them, tyres behind, and an apron painted with four bays at the
  front, red trim); the refining, renewable, and parts buildings are described in art-style.md;
  every powered building also has a wooden power pole with a yellow band. The
  truck (a unit, not a building) is a small flatbed, 1.6 long and 0.8 wide, with a red cab and an
  empty bed the presentation sets the cargo on. The front
  marks the facing, so a
  rotated building reads as rotated.
- `BuildController` drives build mode: a building is selected from the build menu (B; see
  presentation.md), and only an unlocked one can be (`Select`); Escape cancels; R rotates the
  facing. The ghost is a translucent copy of the selected building's
  model, turned to the chosen facing, over a thin plate covering the exact footprint; it is placed
  at the anchor whose footprint center is nearest the mouse's ground point, and every surface of
  it is tinted green when placeable and affordable, red when not. Left-click issues the placement command.
- The pointer is the viewport mouse position unless `PointerOverride` holds a world ground point
  (set by scenarios); that point is projected to the screen each frame and then goes through the
  same screen-to-ground ray, so aiming stays fixed on the ground while the camera moves.
  `CurrentGhost()` reports the ghost (anchor, size, center, placeability, fields in range) for the
  current pointer, and `ResetBuildMode()` returns to no selection, facing North, and the real mouse
  (used by the `initMap` testing command).
- Outside build mode, the placed building under the pointer gets a thin accent outline (a
  frame of four bars 0.14 units wide just outside its footprint, unless the pointer is over UI), and a left click on it opens its detail
  panel (see presentation.md); a left click on the world that hits neither a building nor a
  resource field (which opens its own panel, see resources.md) closes a panel. The building the detail panel shows (`Focused`) keeps its outline until the panel
  closes, so the player can tell which one they are looking at.
- For an extractor, the ghost also shows its work area as a flat translucent disc of the work
  radius around the footprint center and highlights each field in range of a type it works.
- **Line tools.** The build menu's Road and Bridge cells select a line tool (`BuildController.Line`,
  `LineTool`) instead of a building. For the road the pointer names the brush whose center is the
  cell corner nearest it (its corner cell one less on each axis); for the bridge, the cell under
  it. The left button pressed starts a drag; its release lays the line from there to where the
  pointer is (`TryLayRoad`, `TryLayBridge`; terrain.md), and a click without a drag stamps the
  road's brush once. Shift with the left removes instead. The line tool takes only the left button
  (without Ctrl), so a right drag still pans and a right click still walks. Pressing the left
  button during a drag, or Escape, cancels it; Escape again leaves build mode. The ghost is a plate
  on each road cell of the stroke (the brush's four cells before a drag starts) or each bridge tile
  of the line: green to lay, amber where the stock runs out, red where it cannot go, and a remove
  tint on what a removing drag would take. The placement tooltip names the tool, its price ("2
  Stone per 4 cells, 3 on Sand, Snow, and Mud"; "12 Wood and 4 Stone a tile; straight over
  water"), and, during a drag, the cells and cost ("Road: 28 cells, 14 Stone"), short amounts
  marked, or what is wrong with a bridge, and the keys ("Drag to lay   Shift-drag to remove   Esc
  cancel").
- The build menu lists the buildings one tier at a time (a tier picker; Road and Bridge among Tier
  1's), and
  while placing, a tooltip beside the pointer shows the building's name, its cost, and for an
  extractor, the count of fields in range. A cost amount the stockpile is short of shows what it
  holds, as "15 Stone (have 3)". See presentation.md and ui-style.md.

## Related

- resources.md (stockpile, fields, range), simulation.md (commands, grid), presentation.md (views,
  screen UI, build UI).
