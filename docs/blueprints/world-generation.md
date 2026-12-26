# World Generation Blueprint

## Overview

How the world is stored and generated: chunks of map cells, the two kinds of world (bounded and
generated), and the generator that turns a seed and a planet into terrain, biomes, mountains,
rivers, and deposits, chunk by chunk as the player explores. The terrain model it fills is in
terrain.md; the deposits it places are in resources.md.

## Current state

### Chunks

- A `Chunk` is `Chunk.Size` x `Chunk.Size` = 64 x 64 map cells (256 x 256 world units) and holds
  each cell's terrain, biome, feature, and river flow. `Chunk.Of` converts a map cell coordinate to
  its chunk coordinate by floor division (so chunks run negative), and `Chunk.Origin` gives a
  chunk's first map cell. Chunk (0, 0) holds map cells 0 to 63 on each axis.
- The simulation stores chunks in a dictionary by chunk coordinate. Every terrain, biome,
  feature, and river read goes through it (`MapTerrainAt` and the others in terrain.md), and so do
  the debug edits.

### Worlds

`WorldSettings` picks the kind of world; `Simulation.World` reports it.

| Kind | Bounded | Built | Fog |
|---|---|---|---|
| TestMap | 16 x 16 map cells in chunk (0, 0) | the fixed test layout and its fields (terrain.md, resources.md) | no |
| Empty | 24 x 24 map cells in chunk (0, 0) | all Grassland grass, no features or fields | only if asked |
| Generated | no edge | chunk by chunk from a seed and a planet | always |

- A bounded world behaves as a fixed rectangle: `MapWidth`, `MapHeight`, `GridWidth`, and
  `GridHeight` give its size, `InBounds` and `MapInBounds` test against it, reads outside return
  the defaults (Grass, Grassland, no feature, no river), a river flowing off its edge connects, and
  the player is kept inside it. Its player spawns at `(32, 0, 32)` (`BoundedSpawn`), the test
  map's center; the empty map is 24 x 24 so the 10 x 16 HQ and the tests' layouts fit beside it.
- In a generated world every cell is in bounds and `MapWidth` and the other sizes throw. A chunk
  is generated the first time anything needs it: each step generates the player's chunk and the
  chunks within `LoadRadius` (1) of it, a 3 x 3 block, and any read or edit elsewhere generates
  that chunk on demand. Generated chunks are kept (their fields deplete, edits stick); nothing is
  unloaded yet. `ChunkCount` and `IsChunkGenerated` report what exists, and `ChunkGenerated`
  reports each new chunk.
- A generated chunk's deposits are added to the field list as it is generated.
- `new Simulation()` builds the test map; `new Simulation(WorldSettings.Generated(seed))` a
  generated world on the starter planet. `Debug.ResetToEmptyMap(fog, size)` and
  `Debug.ResetToGeneratedWorld(seed)` replace the whole world (clearing fields, buildings, the
  stockpile, launches, what is explored, and which resources are discovered) and put the player
  at the new spawn.
  `Debug.RevealAll()` explores every cell of every existing chunk.
- A world with fog starts with only the cells in sight of the spawn explored (simulation.md).
- The game runs a generated world from `--seed=<n>` (after the `--` separator), or a random seed.

### The generator

`WorldGenerator(seed, planet)` generates one chunk at a time. Everything is a pure function of the
seed, the planet, and the map cell's position, using the simulation's own seeded noise (`Noise`:
an integer hash, smooth value noise, fractal octaves, and ridged noise; engine-free and
deterministic), so chunks can be generated in any order and agree along their borders. A chunk is
generated with a 4-cell margin of its neighbors' cells so that every lookup across its border sees
what the neighbor chunk itself holds. Within a chunk, region site positions are computed once into
a small grid, rather than per lookup; river traces are cached per generator (below). A chunk takes
about 1.5 ms in a Release build (about 6 ms in Debug, as the tests run); building a generator (its
climate bands and the spawn search, which generates the chunks around the spawn) about 25 ms in
Release (about 125 ms in Debug). Profiling shows no single hot spot: the time is the noise itself
and the nearest-site lookups, with the climate bands' 9,216-site sample about a fifth of building
a generator.

**Planet.** `PlanetDef` holds a planet's rules: each biome's weight (a biome's share of the planet
is its weight over the total), its day's shape, a `DayCycle` (`LightHours` from first light to dark,
twilights included, centered on midday, and `TwilightHours` for each of dawn and dusk, through which
the light rises or falls linearly; it gives `DaylightAt`, `Sunrise`, and `Sunset`; simulation.md),
and how long its day lasts (`DaySeconds`, 600 unless its size says otherwise). There is a def per
landable kind of planet (space.md): `PlanetDefs.Starter` (every Temperate world's mix),
`PlanetDefs.Barren`, and `PlanetDefs.Ice`. All three have 14 hours of light and twilights of 1.5
hours (first light 5:00, full sun 6:30 to 17:30, dark 19:00); a planet's day length comes from its
size where its def is made (`PlanetDefs.WithDay`; the session's `PlanetDefOf`, space.md).
`PlanetDefs.Named` finds a def by the name a save keeps. The weights (placeholders for tuning with
the survey tool):

| Biome | Starter (Temperate) | Barren | Ice |
|---|---|---|---|
| Grassland | 25 | 5 | 5 |
| Forest | 20 | | 10 |
| Highlands | 15 | 35 | 20 |
| Ocean | 12 | | 25 |
| Desert | 10 | 35 | |
| Swamp | 8 | | |
| Tundra | 6 | 5 | 40 |
| Volcanic | 4 | 20 | |

Deposits follow the biomes, so a Barren world is rich in ores and short of wood and water, and an
Ice world the reverse. No field on an Ice world holds Crude Oil or Sulfur, so it has a motherlode of
its own for them, the Tar Pit (`PlanetDef.OwnMotherlode`; "Motherlodes" below). A biome with no
weight gets no band and never appears. Every world has the starter set (Wood, Wood, Stone) by its
spawn.

**Biome regions.** Region sites sit on a grid every `RegionSpacing` (24) map cells, each nudged by a
hash; every map cell belongs to its nearest site, measured after a noise warp of up to about 7
cells, so region edges wander. A site's biome comes from five climate fields sampled at the site:
continentalness, temperature, moisture, ruggedness, and volcanic hot spots (fractal noise with
features 60 to 140 map cells across). Climate bands are carved in order, each taking the sites
highest on its key among those not yet taken: Ocean (low continentalness), Volcanic (hot spots),
Highlands (ruggedness), Tundra (cold), Desert (hot and dry), Swamp (wet), Forest (moist), and the
rest is Grassland. Each band's threshold is set from a fixed sample of 9,216 sites so the band takes
the planet's share. Neighbors follow the climate (tundra and desert sit at opposite ends of
temperature), regions are typically 15 to 40 cells across, and a biome often spans chunk borders.
Averaged over seeds, each biome's share is within a few points of its weight (a fifth of a large
one: Ice's 40% Tundra measures about 44%, and Ocean reads a little low around the spawn, which is
never in the sea); any one area of a
few chunks varies, as large biomes do.

**Terrain.** Each cell takes its biome's base terrain, plus patches from a fine noise field:

| Biome | Base | Patches |
|---|---|---|
| Grassland | Grass | ShallowWater ponds |
| Forest | Grass | none |
| Highlands | Rock | Grass in the lower parts |
| Desert | Sand | Rock outcrops; salt flats (below) |
| Swamp | Mud | ShallowWater pockets |
| Tundra | Snow | Rock outcrops |
| Volcanic | Rock | Lava pools |
| Ocean | DeepWater | ShallowWater within 2 cells of land |

**Salt flats.** Desert Sand gains salt flats (terrain.md) from placed sites, after the patches.
Each square of `SaltFlatSpacing` (18) map cells holds one site: an ellipse at a hashed spot in the
square with hashed half-widths from `SaltFlatMinRadius` (1.75) to `SaltFlatMaxRadius` (3) map
cells, its edge roughened by a little noise. A cell inside a site becomes SaltFlat when it and its
8 neighbors are all Desert Sand (so a flat borders only Sand, and never a rock outcrop, the sea,
or another biome), and it lies in a 2 x 2 block of such cells (so the smallest flat holds a Brine
Well). Sites that land off Desert Sand make nothing, and edges trim others, so a desert holds
about one flat per 400 of its map cells, 2 to 6 cells across (most 3 to 6), about 14 cells each.
Flats take no mountains, rivers (a river reaching one ends at its rim), fields, or motherlodes.
Chunks saved before salt flats existed keep their terrain (saving.md); only chunks generated since
have them, so a flat may stop short at such a chunk's border.

**Mountains.** In Highlands and Tundra, ridged noise above a threshold makes ranges, and a second
noise field breaks them into segments, so ranges always have passes. Grassland, Forest, and
Volcanic cells get a rare single peak (a hash below 0.003). Mountains only go on terrain that takes
features.

**Rivers** (`WorldGeneratorRivers.cs`). Rivers are traced downhill from upland sources over a
hidden routing field (broad fractal noise with a little fine detail so long runs bend; the world
stays flat). Each `RiverSourceSpacing` (48) map cell square holds one hashed source candidate,
kept with `RiverSourceChance` (0.8) when it is open land at least `RiverSourceMinRoute` (0.1) high.
To rivers a cell is **water** (the base terrain is water), **blocked** (the spawn clearing, terrain
that takes no features, a salt flat, a mountain), or **open**. From a cell a river steps:

1. into water beside it (the first in North, East, South, West order), which ends it;
2. else down the steeper axis of the slope there, when that neighbour is open and lower, so rivers
   run straight for long stretches and turn where the slope turns;
3. else to its lowest open neighbour lower than it;
4. else it ends.

A river also ends after `RiverMaxLength` (300) cells, and one shorter than `RiverMinLength` (60) is
dropped, so dips and ponds near a source leave no stubs. The step depends only on the cell, so a
river is a function of world position: two rivers that meet follow one path on (a join), and each
chunk traces every source within `RiverMaxLength` of it and marks its own cells, so rivers cross
chunk borders exactly whatever order chunks are made in. Steps go only across edges, so a river is
always joined edge to edge (no diagonal gaps). A river cell flows along its next step; at a
river's end it flows toward its lowest neighbour that is not a river cell flowing into it (so the
end is an End or a Pool and never points back up its own river). The connection rules in
terrain.md give every shape. Traces and each cell's river ground are cached under a lock and
forgotten when the spawn moves (the clearing and the spawn site's biome change). Chunks saved
before traced rivers keep their old noise rivers (saving.md); only chunks generated since have
traced ones, so a river may stop at such a chunk's border.

**Deposits.** Each biome has a field density and a weight per deposit type (`BiomeDef.FieldDensity`
and `FieldWeights`):

| Biome | Density | Deposits (weight) |
|---|---|---|
| Grassland | 0.013 | Wood (2), Stone (1), Iron Ore (1), Limestone (1) |
| Forest | 0.15 | Wood (1) |
| Highlands | 0.023 | Iron Ore (3), Copper Ore (2), Coal (2), Stone (2), Bauxite (1), Limestone (1), Quartz (1) |
| Desert | 0.013 | Sand (3), Copper Ore (1), Crude Oil (2), Bauxite (1), Titanium Ore (1) |
| Swamp | 0.02 | Wood (2), Sulfur (1) |
| Tundra | 0.01 | Iron Ore (2), Quartz (1), Titanium Ore (1), Rare Earths (1), Uranium Ore (1) |
| Volcanic | 0.013 | Iron Ore (2), Stone (2), Sulfur (2), Crystals (1) |
| Ocean | 0 | none |

Amounts are 350 for most Grassland, Desert, Swamp, and Tundra fields, 550 in Highlands and
Volcanic (400 for Highlands Copper Ore), 700 for Crude Oil, 200 for Rare Earths and Uranium Ore,
and 150 for Crystals. Wood is a stand of trees: 250 in Forest, 150 elsewhere. A field lasts part of
a stage of the game, not most of it, so a base keeps finding and claiming new fields.

A cell is a candidate when a hash falls below its biome's density, its terrain is walkable and not
a salt flat, it has no feature, and it is not within 2 cells of the spawn; a candidate becomes a field only if none of
its 8 neighbors is a candidate with a lower hash, so fields never touch and paths stay open. A
second hash picks the type by weight, and the field takes the biome's amount for it.

### Spawn

- The spawn is chosen when the generator is built. The first candidate is the center of chunk
  (0, 0), map cell (32, 32); later candidates are cells within `SpawnSearchRadius` (96) map cells of
  it, picked by a hash of the seed and the attempt number, so the same seed always gets the same
  spawn.
- A candidate is accepted when the region whose site is nearest it has a base terrain that can be
  built on (not Ocean, nor Swamp's Mud) and it appears to have an exit: with the spawn placed there,
  a walk over open map cells (walkable terrain, no mountain, river, or field) reaches a cell at
  least `SpawnExitDistance` (40) cells away on either axis. The chunks around the candidate are generated
  for the check; the chosen candidate's chunks are handed to the world instead of being generated
  again. After `SpawnAttempts` (100) candidates without an exit, the last one is used.
  `SpawnAttemptsUsed` reports how many were tried (1 for most seeds: of seeds 1 to 48, 10 needed 2
  to 4, nearly all for a center in the sea or a swamp). The search runs once, at world creation.
- The spawn region keeps the biome its climate gives it: of seeds 1 to 48, 19 start in Forest, 14
  in Grassland, 9 in Highlands, 3 in Tundra, and 3 in Desert. Every cell within
  `SpawnClearRadius` (10) map cells of the spawn is its own region's base terrain, with no patch,
  mountain, or river, so the edge of the clearing can be another region's (a coast's water, a
  swamp's Mud). No field lies within `SpawnFieldGap` (2) cells of it.
- The HQ stands just north of the spawn (`HqAnchor`, see buildings.md): no field is placed on a
  map cell under its footprint, the same way none is placed near the spawn. A world made for
  scouting (`WorldSettings.Scouting`: a planet landed on with no base, space.md) is generated the
  same, ground kept clear under where the HQ would go, but no HQ is placed; the player places one
  later from an Outpost Kit.
- **The starter set** (`StarterSet`: Wood, Wood, Stone; `StarterFields` lists where they went) is
  the one thing placed for the player: building materials only, so ores, Coal, and Crude Oil are
  found by exploring. With the spawn chosen, its already generated chunks are searched for open
  cells (walkable, no feature, not near the spawn or under the HQ, no rolled field) between
  `StarterRingMin` (4) and `StarterRingMax` (6) map cells of the spawn, inside the starting sight;
  the ring widens a cell at a time up to `StarterRingLimit` (16) if too few are open. Cells are
  taken in an order hashed from the seed (`SaltStarter`), none touching another starter field;
  each holds `StarterFieldAmount` (350) whatever its biome. Rolled fields touching a starter field
  are dropped, so fields still never touch. The bounded maps have no starter set.
- **Motherlodes:** each chunk has a `MotherlodeChance` (1 in 5, by a hash of the seed and the
  chunk) of one motherlode (resources.md). It goes on the 2 x 2 block of map cells, with its ring
  of cells around it inside the chunk, whose four cells are open (walkable, not a salt flat, no
  feature) and of
  biomes that host its kind, at least `MotherlodeSpawnDistance` (24) map cells from the spawn, with
  the lowest cell hash; the kind is the block's biome's, a second hash picking where the biome hosts
  two. Rolled fields on or touching the block are dropped. `GeneratedChunk.Motherlodes` carries
  it to the world.
- **The sure motherlode** (`WorldGeneratorSureMotherlode.cs`): every world of a planet with an
  `OwnMotherlode` holds one of that kind, chosen with the spawn (`SureMotherlode`). On Ice it is a
  Tar Pit, which also forms by chance: a block in Tundra there is a Tar Pit or Mineral Sands, half
  and half.
  - It lies `SureMotherlodeMin` (60) to `SureMotherlodeMax` (150) map cells from the spawn, on a
    block that hosts its kind and that the player can walk to from the spawn. Terrain, mountains,
    and rivers bar that walk; fields do not, since they can be walked round or worked out.
  - The chunks the walk reaches are tried in an order hashed from the seed (`SaltSureMotherlode`),
    and the first with a block that fits gives the one with the lowest cell hash. When none fits, the
    range widens a chunk at a time up to `SureMotherlodeLimit` (600).
  - A start with no such ground (a small island or a walled-in pocket, about 1 in 200) takes it
    from `MotherlodeSpawnDistance` (24) out, in any biome.
  - Its chunk holds it in place of any it would have rolled.

### Survey tool

`src/Telaelus.Survey` is a console tool that reports what generation puts around a world's spawn,
for checking spawn rates without playing: `dotnet run --project src/Telaelus.Survey -- (--seed <n> |
--save <name or path>) [--planet <name>] [--radius <r>] [--find <resource>]...`, `--map [--fields
<a,b>] [--out <file>] [--trail <file>]`, `--rivers [--seeds <a-b>] [--radius <r>]`, or for a server
seed's solar systems `--seed <n> --systems [--ids <a-b>]` and `--seed <n> --system <id or name>`.

- **The world:** `--seed` takes a planet's world seed (as F3 on the planet and
  `--system` show it), read as a Temperate world unless `--planet <Starter|Barren|Ice>` says
  otherwise; `--save` reads the start planet's seed and kind
  from a `.save` file, given as a
  path or as a save name in the game's saves folder (`%APPDATA%/Godot/app_userdata/Telaelus/saves`).
  A save whose world is not generated is refused. The tool builds the `WorldGenerator`
  as the game does, so the spawn, starter set, and chunks match the game's.
- **The grid:** the chunks within `--radius` (default 2, a 5 x 5 grid) of the spawn chunk. For
  each it prints the field count (rolled fields plus the starter set), the biomes by cell count
  and share, the fields by type and share, and any motherlode with its yields and cell; then the
  grid's totals: field count, biome shares, each resource's count and share, and motherlodes by
  kind.
- **Find:** each `--find <resource>` (the enum name or display name, ignoring case and spaces)
  lists every field of that resource in the grid, nearest the spawn first, with its map cell,
  chunk, offset from the spawn cell, straight-line distance in map cells, biome, and whether it is
  a starter-set field, then the grid's motherlodes that yield it. An unknown name prints the valid
  names and exits with code 2.
- **Rivers:** `--rivers` measures the rivers within `--radius` (default 5, an 11 x 11 grid) of
  each spawn over `--seeds` (a range, default 1-8): river counts joined across edges and across
  corners too (equal when no river has a diagonal gap), cells per river and span (the longer side
  of its bounding box) as median, p75, p90, and longest, how many span 64 and 128 or more, river
  cells as a share of land, ends into water and on dry land, joins, straight cells (those a bridge
  can cross), and milliseconds per chunk. Over seeds 1-8 at radius 5: 167 rivers either way, a
  median of 90 cells (p90 192, longest 405), a median span of 69 (longest 198), 0.54% of land, 76%
  straight, and 1.5 ms a chunk.
- **Map:** `--map` draws the grid as a PNG instead of printing it (`WorldMap.cs`, written by the
  encoder in `Telaelus.Imaging`'s `Png.cs`, shared with the AI arena's trails, with no image library): terrain at 2 pixels a map cell in one color per
  terrain type, a faint line along each chunk's edge, the spawn (where a new game's HQ stands) as a
  white circle, and a legend strip under it. `--radius 0` draws only the spawn chunk (128 x 128
  pixels). `--fields` takes a comma-separated list of deposits (names as `--find` takes them) and
  marks each field of them, starter set included, with a small square in a color per deposit
  (magenta, yellow, cyan, orange, white, black, purple, pink, in the order listed); the legend
  names each with its count in the grid. A name that is not a deposit prints the deposits and
  exits with code 2. `--out` names the file (relative to the repo root; default
  `test-output/maps/<yyyyMMdd-HHmmss>-seed<n>.png`), and the tool prints the path.
- **Map of a save:** with `--save`, the terrain is still drawn from the generator, and the save
  (loaded with `Simulation.FromSave`) is drawn over it: map cells it has not explored at half
  brightness, its buildings (a small gray square each; Outposts a larger orange square, red when
  offline; Relays a blue diamond; the HQ the spawn's circle), and the player as a black cross.
  `--fields` still marks every generated field, so a field not found is one in a dimmed area; each
  legend count adds how many lie on explored cells (`Crude Oil (115, 12 explored)`). The caption
  adds the play time, the building count, the explored cells, and how many of those lie outside the
  drawn grid. `--trail` takes a bot run's `<world>-<bot>.snapshots.jsonl` and draws the player's
  position in each snapshot as a line from blue (first) to red (last), reading only `player` as
  plain JSON (`Trail.cs`), so the survey does not reference the bots. A trail whose run report
  (beside it) names another world, or `--trail` without `--save`, is an error.
- **Solar systems** (`Systems.cs`; space.md, "Which system"): here `--seed` is the server seed.
  `--systems` prints a line per id in `--ids` (default 0 to 19): the id, the name, the number of
  fields, and the planets' kinds in orbit order, `*` marking the default start planet. `--system`
  prints one system by its id or its name: each planet's kind, orbit, and radius, each landable
  one's world seed and day, and each field with its patrol's size.
- It only reads the world: it runs no simulation steps, and writes nothing but the map.

## Related

- terrain.md (the terrain, biome, and feature model; the test map), resources.md (deposits and
  fields), simulation.md (the grid and the step), presentation.md (render tiles),
  docs/game-plan.md (planets and signature resources).
