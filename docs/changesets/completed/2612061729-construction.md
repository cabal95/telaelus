# Construction

- Status: Implemented
- Id: 2612061729-construction
- Depends-on: 2612061527-building-sizes

## Summary

A placed building takes time to build before it works: about 10 seconds, longer for bigger
buildings. While it builds, the map shows a construction scene in its place: scaffolding that
rises in stages for wood and stone buildings, and a steel frame with a swinging crane for
buildings with metal in their cost. The scenes are made of pieces 2 cells wide, so they fit every
footprint.

## Motivation

From `TODO.md`: "I think it would be good if buildings took time to build, during which a
construction scene was displayed. Maybe 10s of constructions. Minimal animation, a crane arm
moving back and forth for example would suffice on buildings with metal. For pure wood/stone
buildings, maybe scaffolding that appears in 3 or 4 animation frames. Animations should be
designed in pieces so they fit any footprint size ... Each piece should be sized as a multiple of
cell sizes so they can be replicated/placed in multiple spots as needed."

The building sizes changeset made every footprint even (4, 6, 8, 10, 12, 16, 20 cells), so
pieces 2 cells wide tile all of them.

## Design

### Build time

- Each building has a build time by size (`BuildingDef.BuildSeconds`):

  | Size | Build time |
  | --- | --- |
  | 4 x 4 (Small Hub, Relay) | 6 s |
  | 6 x 6 | 8 s |
  | 8 x 8 | 10 s |
  | 10 x 10 | 12 s |
  | Shipyard (12 x 20) | 16 s |

  The HQ is placed by the world, already built.
- A building under construction has the seconds left (`Building.BuildLeft`, 0 once built). It
  counts down every step from placement, at a flat rate. Power, the network, being switched off,
  and the player's position do not affect it. The cost is paid when it is placed, as now.
- **Under construction a building only occupies its cells.** It does not run, draw or supply
  capacity, link or cover as a hub, raise storage limits, take trucks, research, or launch. A
  Depot's first truck arrives when it is built, and a Forester plants its plot then.
- **Nothing can be set while it builds.** No orders, recipes, fuel, trucks, research, or switching
  it off: the sim refuses those commands for a building under construction, and the panel does
  not offer them.
- **Cancel** takes the place of Destroy while it builds. It asks no confirmation and refunds the
  whole cost (nothing was built); the building and its construction go.
- **An upgrade is built too.** The building stops working, shows the construction scene, and
  takes the new level's build time. When it finishes it works at the new level. The settings it
  had before stay as they were, but cannot be changed until it is built.
- **Cancelling an upgrade** asks no confirmation, refunds the whole upgrade price, and puts the
  building back at its previous level, working again with the settings it had.

### Status

- A new state, **Building**, comes before every other. The status plate and outline show it the
  way they show Idle.
- While a building is under construction, its detail panel shows only:
  - the turntable, as today (the model of the level being built);
  - "Under construction";
  - a progress bar toward done;
  - a **Cancel** button where Destroy sits.

  Every other section (recipe, fuel, orders, trucks, research, storage, upgrade, on/off) is hidden
  until it is built. An upgrade under construction shows the same panel. Storage buildings and
  hubs show it too.

### The construction scene

- **Which scene:** a building whose cost holds anything but Wood, Stone, or Lumber gets the
  **crane** scene. The others, all tier-1 buildings, get **scaffolding**: the Mine, Lumber
  Camp, Smelter, Silo, Warehouse, Depot, Small Hub, Water Wheel, Water Pump, Sand Collector,
  Glassworks, Forester, Charcoal Kiln, and Sawmill. It is read from the cost, with no new field.
  An upgrade uses the scene of the level it builds.
- **Pieces** (asset factory, `construction/` models), each a multiple of 2 cells:
  - a **foundation** tile, 2 x 2 cells, laid over the whole footprint;
  - **scaffolding**: a corner post and a 2-cell side bay, one level tall, stacked up to three
    levels round the footprint's edge, with planks on top of each level;
  - **steel frame**: a column for each 2-cell grid point on the edge and a 2-cell beam between
    columns, stacked up to three levels;
  - **material piles**, 2 x 2 cells: logs, stone blocks, and steel beams, set on the foundation
    inside the edge;
  - a **crane**: a lattice tower on a 2 x 2 base at one corner of the footprint and a jib with a
    hook, as separate models so the jib turns. The tower's height and the jib's length scale with
    the footprint's long side, so the hook reaches the middle.
- **Stages** by progress (scaffolding in 4 frames, as the TODO asks):
  1. 0 to 25%: the foundation and material piles;
  2. 25 to 50%: scaffolding (or frame) one level high;
  3. 50 to 75%: two levels;
  4. 75 to 100%: three levels, the piles mostly gone.

  The stage steps, without tweening between frames. The crane's jib swings back and forth
  (about 60 degrees either way, a 6 s period) the whole time. When the building is done the scene
  goes and the model appears.
- The scene is placed from the footprint, so the same pieces build a 4 x 4 Small Hub and the
  12 x 20 Shipyard. The number of levels and the piece height stay the same for every size.
- The build ghost is unchanged.

### Saves

- `BuildingData.BuildLeft` is saved. It defaults to 0 (built), so saves need no new version.

### Bots, demo, trainer

- **The bot** counts a building under construction as coming, not missing:
  - its supply counts toward capacity it has planned;
  - an unbuilt hub counts as reach, so no second hub is placed toward the same spot;
  - an unbuilt maker is not read as starved of inputs;
  - a Depot is not offered trucks until it is built.

  It waits through construction as it waits for anything else. Launch times grow a little.
- **The demo town** steps through construction after placing its buildings, before it upgrades
  its Mine, buys trucks, and runs its 300 s, so the demo save shows a working town.
- **The trainer's** "hold [E]" step already waits for the Lumber Camp's Wood, so it waits out the
  8 s too. Its text is unchanged.
- **Debug placement** (`sim.Debug.PlaceBuilding`, and the scenario step `placeBuilding`) places
  a building already built, so tests and scenarios that set up a town stay as they are. Its
  option `built: false` places it under construction. Scenario clicks place through the player's
  path, so they build.

## Code changes

- `src/Telaelus.Sim/BuildingDefs.cs`: `BuildSeconds` from the footprint; `UsesCrane` from the cost.
- `src/Telaelus.Sim/Building.cs`: `BuildLeft`, `Built`.
- `src/Telaelus.Sim/Simulation.cs`:
  - `TryPlaceBuilding` starts construction;
  - `StepBuildings` counts it down and skips unbuilt buildings;
  - on completion, the Depot's truck, the Forester's plot, and `RecomputeNetwork`;
  - `TryUpgrade` starts construction at the new level, keeping the previous level to revert to;
  - a `TryCancelConstruction` that refunds the cost in full and removes a new building, or refunds
    the upgrade price and reverts an upgrade to its previous level;
  - the commands that change orders, recipes, fuel, trucks, research, and on/off refuse a
    building under construction;
  - `BuildingStatusOf` returns Building first.
- `SimulationCapacity.cs`, `SimulationNetwork.cs`, `SimulationStorage.cs`, `SimulationTrucks.cs`,
  `SimulationResearch.cs`, `SimulationRenewables.cs`: skip unbuilt buildings where they check
  `Enabled` or `Online` today.
- `BuildingStatus.cs`: the Building state. `SaveData.cs` and `SimulationSave.cs`: `BuildLeft`.
  `SimulationDebug.cs`: `built` option.
- `src/Telaelus/Presentation`:
  - a `ConstructionView` that lays out the pieces for a footprint and stage and swings the jib;
  - `BuildingViews` shows it while unbuilt and swaps to the model when done;
  - `BuildingDetail` shows only the turntable, "Under construction", the progress bar, and Cancel
    while unbuilt;
  - `StateSnapshot` exposes `buildLeft` and the state;
  - the scenario `placeBuilding` step gets the `built` option.
- `src/asset-factory/tools/`: a `construction_gen.py` (or a section of `building_gen.py`) for
  the pieces; exported `.glb` files in `src/Telaelus/assets/models/construction/`; kept previews
  of the pieces and of each stage at 6 x 6 (scaffolding) and 8 x 8 (crane).
- `src/Telaelus.Bots`: the four points under Bots above.
- `src/Telaelus.Sim/DemoTown.cs`: step through construction before the upgrade and trucks; the
  demo save rewritten.
- Tests:
  - `ConstructionTests`: build times by size; nothing works, draws, supplies, links, or stores
    until built; the Depot's truck and the Forester's plot arrive at completion; settings
    commands are refused while it builds; Cancel refunds in full and removes it; an upgrade stops
    the building for its build time, and cancelling it refunds the upgrade price and restores the
    previous level; offline buildings still build; `BuildLeft` survives a save;
  - an integration check that the panel of a building under construction shows only the
    turntable, the status, the progress bar, and Cancel;
  - a scenario `construction.json`: click to place a Lumber Camp and a Burner Generator,
    screenshots at each stage, Working once built;
  - existing scenarios that click to place and then expect a working building wait out its
    build time.

## Blueprint updates

- `docs/blueprints/buildings.md`: a Construction section (build times, what an unbuilt building
  does and does not do, Cancel and its refunds, upgrades), the Building state in the status list.
- `docs/blueprints/presentation.md`: the construction scene and its stages, and the status line.
- `docs/blueprints/art-style.md` and `docs/asset-pipeline.md`: the construction pieces.
- `docs/blueprints/saving.md`: `BuildLeft`; the save version reads 3 (it still says 2).
- `docs/blueprints/bots.md`: how the bot treats unbuilt buildings.
- `docs/blueprints/testing.md`: the new tests and scenario, and the `built` option.

## Verification

- `dotnet test` for the sim, bot, and integration tests.
- The bot pre-check and a batch run against the last one: every world still reaches the launch;
  launch times compared.
- A windowed look at each stage of a scaffolded 6 x 6 and a craned 8 x 8, a 4 x 4 Small Hub and the
  Shipyard under construction, the jib swinging, and an upgrade's construction.
- The Relay's crane on its 4 x 4 footprint, reviewed in the demo world, to judge whether it looks
  too crowded.
- The rewritten demo save loads with every building built.

## Decisions

- **Build time** scales with size, as in the table (6 to 16 s).
- **Upgrades** are built, with the building stopped for the new level's build time. Cancelling
  one refunds the upgrade price and restores the previous level, with no confirmation.
- **The building builds itself** anywhere, whether or not it is online and wherever the player is.
- **The crane rule** stays as read from the cost, so the Relay gets a crane. It is reviewed in the
  demo world to check it does not look too crowded on 4 x 4.
- **Nothing can be set while a building builds.** Its panel shows only the turntable, "Under
  construction", a progress bar, and Cancel (a full refund, no confirmation).

## Implementation notes

- The crane's mast is `2 + ceil(long side / 4)` segments (the generator's preview used 3), so the
  hook hangs just above an 8 x 8's three-level frame.
- Material piles stand on the foundation (0.08 up), and the hook hangs from the jib's underside.
- The bot also counted only online providers when checking headroom, so it placed a second
  provider while the first built: `CapacityFits` now counts a provider under construction that will
  be online. Two of the ten bot-seed test runs then still stalled for want of room on the test
  world's small sand patch (Lumber Camps beside the forest leave space for only one Sand Collector);
  the before-construction code fit a second one only by where a camp happened to land. The test
  world's sand patch is one map row deeper.
- The model generator (`construction_gen.py`) and a scene composer (`construction_scene.py`)
  that renders the kept stage sheets are new asset-factory tools.

## Results

- Sim 511 tests (18 new), bots 79, and integration 97 pass; the headless runtime check is clean.
- Bot batch `test-output/bots/20261206-172043-construction`: 24 of 24 worlds reach the launch.
  Median launch 10.12 h against 10.05 h in the building-sizes batch; the per-world ratio has
  median 0.99 (0.85 to 1.08).
- The windowed scenario and a look at a 4 x 4 Small Hub and Relay, an 8 x 8 crane, a scaffolded
  8 x 8, and the Shipyard show every stage. The user reviewed the Relay's crane on 4 x 4 and
  kept it.
