# Barren Without Grassland, and No Starter Set

- Status: Implemented
- Id: 2612261013-barren-without-grassland
- Depends-on: 2612251649-bot-wood-stall

## Summary

Barren worlds lose the Grassland biome, and their Highlands show much less grass. Volcanic ground
gains **dead trees**, small Wood fields, so a Barren world still has Wood to find. On every planet,
the starter set (two Wood fields and a Stone field placed beside the spawn) goes, and a Forester no
longer needs grass.

## Motivation

- **Barren worlds look too green.** About 11% of the ground around a start is green, and a world can
  have a large meadow beside its spawn. About half of that is the Grassland biome (5% of the
  planet). The rest is grass patches in the Highlands.
- **Grassland's only vital part is its Wood.** No other Barren biome has any, and a launch needs
  about 935. Without Grassland or dead trees, none of 24 bot games launched, even with the starter
  set's 700.
- **A start should be found, not given.** The starter set puts the first Wood and Stone in sight on
  every world, however barren.
- **A Forester is how a base on Barren keeps its Wood,** and with so little grass, some worlds have
  no place for one.

## Design

### Barren's biomes

Grassland goes, and the other weights stay: Highlands 35, Desert 35, Volcanic 20, Tundra 5. Each
takes a little more of the planet, as a share of 95 in place of 100.

What Grassland gave a Barren world, and what gives it now:

| From Grassland | On a Barren world without it |
|---|---|
| Wood fields | Dead trees in Volcanic and the Highlands (below) |
| Ponds | Rivers, which a Water Pump may face. The nearest water is still about 32 map cells away |
| Grass for a Forester | Any buildable ground (below) |
| Limestone fields | Highlands' own Limestone fields, as they are today |
| Stone and Iron Ore fields | Highlands' and Volcanic's own, as they are today |
| Laterite motherlode | Desert |

No field amount changes: every deposit in every biome holds what it holds today. The only new amount
is the dead trees' 35 Wood.

**No Grassland by accident.** Ground that fits no climate band becomes Grassland today. Without a
Grassland share that would still happen to about one cell in 10,000 far from the start. On a planet
with no Grassland weight, such ground takes the last band that has a weight (Desert, on Barren).

### Grass in the Highlands

A Highlands cell is Grass when its patch noise is below -0.3. That level becomes a value of the
planet, -0.58 on Barren, and stays -0.3 on Temperate and Ice worlds. Over 48 Barren worlds, within
96 map cells of the spawn (medians, with Grassland already gone):

| Level | Highlands that are grass | Ground that is green | Nearest grass |
|---|---|---|---|
| -0.3 (today) | 19.5% | 7.0% | 11 cells |
| -0.4 | 11.2% | 4.0% | 12 cells |
| -0.5 | 5.8% | 2.1% | 13 cells |
| **-0.58** | **3.0%** | **1.1%** | **14 cells** |

Every one of the 48 worlds still has grass in that range, at most 58 cells from the spawn.

### Dead trees

Volcanic gains Wood fields of 35 Wood each, by far the smallest of any biome (Grassland and Swamp
hold 150, Forest 250). They get weight 2 beside Volcanic's other deposits, whose weights add up to
7. Volcanic's field density stays 0.013, so dead trees take about 2 in 9 of its fields, and its Iron
Ore, Stone, Sulfur, and Crystals fields get that much rarer.

- **Volcanic ground everywhere gets them,** not only on Barren, since fields belong to the biome.
  Volcanic is 4% of a Temperate world, and no Ice world has any.
- **They have their own look:** bare, dark, broken trunks with no leaves (`tree_dead`, three
  variants), in place of the broadleaf trees Wood draws by default. The Wood they give is plain
  Wood.

**In Barren's Highlands too.** 1 in 13 of the Highlands' fields on Barren is a stand of dead trees
of 35 Wood instead of one of the biome's own deposits, so each of those gets about 8% rarer. The
number of fields stays the same. Highlands cover 35% of a Barren world, so this spreads Wood out:
over 48 worlds, chunks with no Wood fall from 42% to 11%. Temperate and Ice Highlands have none. A
Forester's plot there grows living trees.

### Foresters off the grass

A Forester may stand on any buildable ground on every planet: grass, sand, snow, or rock. It still
wraps exactly one map cell, costs the same, and draws 4 Water. Raising its Water is left for a later
changeset.

### No starter set

No field is placed for the player on any planet. `StarterSet`, its ring, and its 350-unit amount go,
and a start has only what its biomes put there. How far the nearest field is from the spawn, over 48
worlds of each kind, in map cells:

| Planet | Wood: typical | Wood: worst | Stone: typical | Stone: worst | No Wood within 40 |
|---|---|---|---|---|---|
| Temperate | 6 | 31 | 18 | 57 | 0 of 48 |
| Barren | 16 | 80 | 13 | 58 | 5 of 48 |
| Ice | 53 | 195 | 24 | 102 | 27 of 48 |

- The starting sight is 6 map cells, so most starts begin with exploring on foot. Wood is harvested
  by hand, so a start with none in sight is slow, not stuck. Long walks to the first Wood, on Ice
  above all, are meant to be part of the challenge, so spawns are not picked for having Wood near.
- The resource check finds all 48 worlds of each planet winnable. Barren is the tightest: its Wood
  in the bots' reach is 9.5 times what a launch needs at the least, and 12.8 times typically.

### How it plays

The bots played 24 worlds of each kind, against the same worlds before this change:

| Planet | Launched before | Launched now | Median launch before | Median launch now |
|---|---|---|---|---|
| Temperate | 24 of 24 | 24 of 24 | 11.9 h | 12.7 h |
| Barren | 23 of 24 | 23 of 24 | 11.7 h | 13.1 h |
| Ice | 24 of 24 | 24 of 24 | 17.1 h | 17.9 h |

- **Barren was tuned to get there.** Volcanic dead trees of 25 Wood launched 20 of 24, and of 35
  Wood 22. Adding the Highlands' trees kept 22 and brought the median from 14.5 h to 12.5 h. The
  last two, worlds 13 and 23, have no grass within 40 map cells of the spawn, so the bot never
  found a place for a Forester. With Foresters off the grass, both launch.
- **World 8 is the one that stalls,** at Tier 4. All 20 of its Water is taken, 6 by an Electrolyzer
  whose stores are full, so the bot never switches its Chemical Plant, Concrete Mixer, or Fabricator
  back on. That is how the bot shares Water out, not a lack in the world, and is left for another
  changeset.

### Saves

`SaveFormat.Version` stays 6, and older saves still load. A save holds every generated chunk in
full, so explored ground stays as it was, starter fields included. Only chunks generated after
loading follow the new rules:

- **Barren** shows seams: a meadow, the Highlands' grass, or a river can stop at a chunk border.
- **Temperate** has none. Some Volcanic fields in new chunks are dead trees.
- **Ice** does not change, having no Volcanic and the same grass level.

### Out of scope

- Ice's 5% Grassland, and the grass in Temperate and Ice Highlands.
- Other new trees.

## Code changes

- `PlanetDef.cs`: Barren without Grassland, and the planet's Highlands grass level and dead trees.
- `WorldGenerator.cs`: the grass level is read from the planet, and ground outside every band takes
  the last band when the planet has no Grassland.
  The starter set goes: `StarterSet`, `StarterFields`, the ring, and what reads them
  (`SimulationWorld.cs`, the survey tool, and the bots' resource check).
- `BiomeDefs.cs`: Volcanic's Wood, and the Highlands' amount for it.
- The demo save is written again only if its town no longer builds without the starter fields.
- `SimulationRenewables.cs`: `Placement.OpenGrassCell` becomes `OpenCell`, without the grass check.
- **Asset factory:** `resource_gen.py` makes `tree_dead`, with its kept previews.
- `NodeModels.cs` draws it for Wood in Volcanic and the Highlands, and `FieldPictures.cs` takes its
  picture.
- `Trainer.cs`: the gathering step says to find some trees, since none may be in sight.

## Blueprint updates

- `world-generation.md`: Barren's weights, the ground outside every band, the Highlands grass level,
  Volcanic's deposits, and no starter set.
- `buildings.md`: the Forester's placement.
- `bots.md`: the resource check no longer counts starter fields.
- `resources.md` and `terrain.md`: Wood in Volcanic and the dead tree family.
- `art-style.md`: the dead trees' colors, if they need new ones.
- `testing.md`: the new tests. `saving.md` only if the demo's town changes.

## Verification

- **Unit tests, sim:**
  - A Barren world has no Grassland and no standing water, near the start and thousands of cells
    out.
  - Barren Highlands have less grass than Temperate ones, and still some near every start tried.
  - Volcanic and Highlands ground holds Wood fields of the amount above, and no field of it is
    larger.
  - No field near a start holds an amount other than its biome's. The starter set's own test goes.
  - A Forester may be placed on grass, sand, snow, and rock, and not on mud or water.
  - A Barren save from before this change loads, keeps its ground and fields, and explores new
    ground.
  - The biome mix test still passes for all three planets.
- **Resource check:** `check --planet Barren --seeds 1-48` finds all 48 worlds winnable, as do the
  same checks for Temperate and Ice.
- **Batches** on the final code, 24 worlds each with a 30-hour limit: Barren launches at least as
  many as today (23 of 24), and Temperate and Ice launch as many as they do today. Any that does not
  launch has its cause written here.
- **By eye:** the map of world 1594829997 beside today's, the dead trees in the game, and their
  previews.
- `dotnet test` passes for the sim, the bots, and the integration tests.
