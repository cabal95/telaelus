# Traced Rivers and Bot Bridges

- Status: Implemented
- Id: 2612051458-traced-rivers
- Depends-on: 2612051337-bot-precheck

## Summary

Rivers are traced downhill from upland sources until they reach water, join another river, or hit
a length cap, instead of following the zero line of a noise field. They run for hundreds of map
cells, flow one way, start in the hills and end in lakes and the sea, so they are real barriers
that a detour or a bridge must answer. A traced river steps only across cell edges, so it is never
broken by a diagonal step, the gap that today splits every river into about five pieces. The
planner bot learns to build bridges when a river stands between it and something it needs.

## Motivation

- TODO: "Rivers aren't long enough ... the bridge really doesn't provide anything."
- Measured over worlds 1 to 8 (every chunk within 5 of spawn, 3,715 rivers): joined across edges
  as the game joins them, the median river is 2 cells, the 90th percentile 15, the longest 98, and
  none spans 64 map cells. Joined across corners too, the median is 19 cells (span 14) and the
  longest 135 (span 86).
- Two causes. The river noise's zero line often steps diagonally, and the game joins river cells
  only across edges, so each diagonal step is a walkable gap. And the mask field allows rivers only
  in small patches (its value above 0.3), so even a whole line ends after about 20 cells.
- Retuning the noise was considered and set aside: long noise zero lines wander and close into
  loops, so they become walls and rings rather than rivers.
- Once rivers are barriers, the bot must cross them: it never builds bridges, so a long river
  would cut it off from fields and frontier on the far side and its runs would stall.

## Design

### Tracing

- **Routing elevation.** Rivers run down a routing field: broad, smooth elevation noise (two
  octaves at scale 220) plus a little fine detail (scale 24, weight 0.06) so long runs bend. It is
  its own function of world position (its own salts), and the old hidden elevation is gone. Raising
  it along mountain ridges was not needed: mountains block rivers, which turn along them.
- **Descent across edges.** From a cell, a river first flows into water beside it, which ends it.
  Otherwise it steps down the steeper axis of the slope when that neighbour is lower and may hold
  a river (land that takes features, not a mountain, not in the spawn clearing, not a salt flat);
  else to its lowest such neighbour lower than the cell; else it ends where it stands. (Plain
  steepest descent made rivers zigzag down every diagonal slope as staircases of Bends, which no
  bridge can cross; the steeper-axis step leaves 76% of river cells Straight.) The step depends only on
  the cell, never on where the river came from, which gives three properties:
  - **No diagonal gaps.** Every step crosses an edge, so a river's cells always join.
  - **No loops.** Each step goes strictly downhill.
  - **Joins are automatic.** Two rivers that reach the same cell follow the same path from there,
    so a tributary flows into the main river, and every chunk agrees on it, without any river
    knowing about another.
- **Flow.** A river cell's flow is the edge its next step leaves by, so it is the same whichever
  river put it there. At a river's dry end it flows toward its lowest neighbour that is not a river
  cell flowing into it (an End or a Pool under terrain.md's rules); the chunk gathers river cells
  one cell beyond its block to see those neighbours. Pointing at any lowest neighbour made 2-cycles
  at pits, and joining a dead end to a river beside it made loops, so neither is done.
- **Sources.** The world is divided into a source grid (`RiverSourceSpacing`, about 48 map cells).
  Each grid cell has one candidate source at a hashed point, kept with a hashed chance
  (`RiverSourceChance`) and only on land that may hold a river, above a routing-elevation
  threshold (uplands, so rivers start in the hills).
- **Length.** A trace stops after `RiverMaxLength` (about 300) cells, which also bounds how far a
  chunk must look for sources. A trace shorter than `RiverMinLength` (60) is dropped wherever it
  ends, so dips and ponds near a source leave no stubs. (Keeping short traces into ponds made many
  tiny rivers.) A trace stops at water; one that reaches another river's cells simply follows them.
- **What a cell must know.** A trace reads each cell's biome, base terrain and mountain from the
  same per-cell functions the chunk pipeline uses; the salt flat rule, which the pipeline applies
  over an array, gains a per-cell form (`SaltFlatAt`). The answers are cached per generator and
  forgotten when the spawn moves. The test that river cells sit only on terrain that takes
  features catches a per-cell salt flat answer that disagrees with the pipeline.

### Generation by chunk

- **Same river in every chunk.** A river is a function of world position: its source and its
  walk. A chunk finds every source within `RiverMaxLength` of its bounds, traces each (or reuses
  the trace), and marks only its own cells, with each cell's flow. A neighbour does the same with
  the same traces, so a river crosses chunk borders exactly, whatever order chunks are made in.
- **Each river traced once.** The generator keeps traces by source, so a river costs once per
  world and each chunk only marks cells. The store is safe to share if chunks are generated on more
  than one thread.
- **What goes away.** The river noise, the mask, and the noise-sign cache (`RiverLineAt`,
  `RiverSign`, `SaltRiver`, `SaltRiverMask`). The connection, shape, channel, walk and bridge rules
  in terrain.md are unchanged.
- **Existing saves.** A save stores the chunks it generated, so its known world keeps its old
  rivers and new chunks get traced ones. A river may start or stop at the edge of what an old save
  had generated. The save format does not change.

### Measuring

- The survey tool gains river measures (`--rivers`): rivers found, cells per river and longest
  bounding-box side (median, 75th and 90th percentiles, longest), river cells as a share of land,
  how rivers end (in water, joining another, at the cap, on dry land), and the joined-across-edges
  count beside the joined-across-corners count, which must now be equal.
- Targets for tuning, over worlds 1 to 8 within 5 chunks of spawn: the median river at least 60
  cells, the 90th percentile at least 150, most rivers ending in water or another river, and river
  cells near today's share of land (0.5%) or a little above, so rivers are longer, not more.

### Bot bridges

- **Reachability for the bot.** The sim exposes which walk region a fine cell is in
  (`WalkRegionOf`, from the walk regions it already keeps), as public read-only state, which fair
  play allows.
- **When it bridges.** When something the bot needs within its explore radius is unreachable
  (a frontier cell the explorer would give up, a field it marked unreachable, a collector no truck
  can reach), the bot looks for a crossing before giving it up.
- **Finding a crossing** (`Bot/Crossing.cs`). Near the player and near the target, every straight
  span of 1 to `MaxBridgeTiles` tiles along X or Z whose near landing is in the player's region and
  whose far landing is explored and cut off, valid by `BridgeProblem`. Cut off means in another
  region, or with no walk round over explored ground shorter than the straight way plus 30 map
  cells. A river can always be walked round at its source, so its banks share one region; judging
  by region alone found no crossing over any river, and searching only near the player missed
  targets the explorer gave up from afar. It picks the span with the least
  walk to the near end plus straight distance from the far end to the target, preferring one whose
  far landing is in the target's region when the target is explored. Bridges need a Straight river
  or ShallowWater under them, so traced rivers' straight runs and narrow lake necks serve.
- **Building it.** Laying the bridge is one action, paid in Wood and Stone (12 Wood and 4 Stone a
  tile), demanded through the bot's usual cost path when short. Afterwards the explorer's given-up
  cells within 48 map cells of the landing and the unreachable fields are cleared, so the far side
  is tried again. (Clearing every given-up cell sent the bot back to re-walk every lake shore near
  the HQ after each bridge, and seven worlds stalled exploring.)
- **Limits.** Wide water (more than 12 fine cells) is not bridged; the bot goes around or gives
  up as today. Trucks use bridges as any walkable cell, so collectors across a river are served.
- **Report.** "Built Bridge" is a milestone, and the report counts bridges built and their tiles.
- **Pre-check.** Unchanged: its reach is a straight line, and with bridges a river no longer
  limits what the bot can reach.

## Code changes

- `src/Telaelus.Sim/WorldGenerator.cs`: a partial class; marks a chunk's river cells and flow from
  the traces; the noise river code removed; the spawn search forgets traces when the spawn moves.
- `src/Telaelus.Sim/WorldGeneratorRivers.cs` (new): the routing field, river ground per cell, the
  per-cell salt flat rule, source grid, step, trace, trace store, and flows.
- `src/Telaelus.Sim/SimulationRegions.cs`: `WalkRegionOf`.
- `src/Telaelus.Survey/Program.cs`, `Rivers.cs` (new): `--rivers` and `--seeds`.
- `src/Telaelus.Sim.Tests/WorldGenTests.cs`: river tests rewritten and added.
- `src/Telaelus.Sim.Tests/TruckTests.cs`: a truck hauls across a bridge.
- `src/Telaelus.Bots.Tests/CrossingTests.cs` (new).
- `src/Telaelus.Bots/Bot/Crossing.cs` (new): finding the best bridge span toward a target.
- `src/Telaelus.Bots/Bot/PlannerBot*.cs`, `Bot/Explorer.cs`: asking for a crossing before giving up
  on an unreachable target; laying it; clearing the given-up and unreachable marks after.
- `src/Telaelus.Bots/Run/RunRecorder.cs`, `RunReport.cs`, `Summary.cs`: the bridge milestone and
  counts.

## Blueprint updates

- `docs/blueprints/world-generation.md`: Rivers rewritten (routing field, sources, steepest
  descent, length limits, the trace store, how chunks mark rivers), and the survey's river
  measures.
- `docs/blueprints/terrain.md`: a note that generated rivers always join across edges (rules
  unchanged).
- `docs/blueprints/bots.md`: crossings and bridges, the same-region read in fair play, the bridge
  milestone and counts.
- `CLAUDE.md`: the survey's `--rivers`.

## Verification

- `dotnet test src/Telaelus.Sim.Tests` (485 pass):
  - `ABridgeToAnIsland_LetsATruckHaulFromItsCollector` (`TruckTests`): a Mine on an island no truck
    can reach; once a bridge joins it to the mainland, the truck drives out and brings its 15 Iron
    Ore to storage.
  - `Rivers_AreTheSameWhateverOrderChunksAreMadeIn`: 5 x 5 chunks made forward and in reverse give
    the same river cells and flows.
  - `Rivers_JoinAcrossEdgesAndRunLong`: rivers counted across edges and across corners are equal
    (no diagonal gaps), none is a lone cell, and the longest is at least 100 cells.
  - `Rivers_FlowIntoRiversOrWater_AcrossChunkBorders`: a river beside water flows into it, and
    following flows across chunk borders never loops.
  - `Rivers_KeepOffTheSpawnClearingMountainsAndWater`: no river cell in the spawn clearing or on
    terrain that takes no features (water, salt flats, lava).
- `dotnet test src/Telaelus.Bots.Tests` (78 pass):
  - `WaterBetweenTheBotAndWhatItNeedsIsBridged`: a map split by a strip of shallow water with Iron
    Ore and Coal beyond it; the bot builds a bridge and makes its Iron. (The test uses water: a
    river cannot wall a map, because its upstream end leaves a bank to walk past.)
  - `WaterWithAWayRoundIsWalkedRound`: the same strip with a gap; the bot walks round and builds
    no bridge.
- `dotnet test src/Telaelus.Integration.Tests`: 93 pass.
- Survey over seeds 1 to 8, 11 x 11 chunks round each spawn (`--rivers`):

  | Measure | Noise rivers | Traced rivers |
  |---|---|---|
  | Rivers, joined across edges / corners too | 3,681 / 721 | 167 / 167 |
  | Cells per river: median, p90, longest | 2, 15, 98 | 90, 192, 405 |
  | Longest span | 63 | 198 (median 69, p90 113) |
  | Spanning 64 / 128 or more | 0 / 0 | 94 / 14 |
  | Share of land | 0.58% | 0.54% |
  | Ends into water / on dry land; joins | 472 / 1,224; 2,551 | 49 / 81; 44 |
  | Straight cells | not measured | 76% |
  | Chunk generation (Release) | 1.3 ms | 1.5 ms |

  The length and share targets are met: median 90 cells (target at least 60), p90 192 (at least
  150), and about the same share of land. Most rivers still end on dry land (81 against 49 into
  water), short of the target that most end in water or another river: many slopes end in basins
  with no lake.
- `check --seeds 1-24` passes every world.
- Batch, 24 worlds, `--max-hours 30` (`test-output/bots/20261205-145255-rivers5`): all 24 reach the
  launch, as before (`20261205-124708-batch-12`). Median launch 10.1 h (was 10.0 h), mean 12.5 h
  (was 11.7 h). The largest slowdowns are worlds 12 (+4.8 h), 24 (+3.7 h) and 2 (+2.4 h); world 24
  takes 29.1 h, near the cap. 19 runs build bridges: a mean of 11.8, a median of 7, and 52 on
  world 2 (158 tiles). That count suggests the bot bridges small ponds it has not yet seen a way
  round; not tuned here.
- A look in the game (a windowed scenario on world 1): rivers read as long, mostly straight
  channels; where the slope runs diagonally they still step as a staircase.
