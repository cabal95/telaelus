# The HQ on its spawn region's own biome

- Status: Implemented
- Id: 2612131554-natural-spawn-biome
- Depends-on: 2612131304-deep-no-spot-reach-flag

## Summary

The spawn no longer gets a Grassland region and a clearing of Grassland grass made for it. The HQ
stands on whatever biome the spawn's region has, and the spawn search skips a region nothing can be
built on (Ocean, Swamp). The bot's search for Water Pump spots and its fallback from Coal
to Charcoal both relied on the old Grassland start, and both are fixed here.

## Motivation

From the TODO: drop the custom "safe zone" built for the HQ. The HQ is still placed automatically;
having the player walk out and place it is not part of this change.

With the overrides dropped, 36 of the 48 bot worlds start somewhere other than Grassland, 9 of them
in the sea or a swamp. With those 9 moved on to the next spawn candidate, seeds 1 to 48 start in
Forest 19, Grassland 14, Highlands 9, Tundra 3, and Desert 3.

A big run on that world change alone (`20261213-133031-bigrun-no-safe-zone`) reached 369 of 384
against 384 with the safe zone. Three things stalled:

- **Worlds 12 and 48 (14 runs): "no spot for Water Pump" at tier 1.** The safe zone's Grassland
  region had a pond about 11 map cells from the spawn. Without it, the nearest water is 45 cells out
  (world 12's ocean) and 54 cells out (world 48), past the pumps' widest search, 160 units (40 cells)
  from the HQ. With no water seen there, the pump fell back to searching circles around the HQ, which
  never reach a far shore. A player would walk to the shore and build an Outpost (tier 1 does not
  need Water, so research goes on meanwhile).
- **Run 6-1 (Tundra): stalled at tier 4.** Its Coal mines worked out by 14 h and the next Coal field
  lay 137 cells out. The Mine for it was beyond the network, and after 20 minutes of that the bot
  falls back to Charcoal, but the 20 minutes never ran out. A Mine costs 25 Wood, and each think
  that Wood dipped under that, the Mine waited for its cost without searching. That cleared the
  reach-out flag the wait was measured by, so the wait started over every few minutes. Meanwhile
  the burners asked only for Wood, which two Foresters could not keep up with, so power browned out
  and the Steel Beams for the Shipyard never came.

## Design

**World generation.** `BiomeAt` and `SiteBiome` drop their Grassland overrides. `HasExit` also
turns down a candidate whose spawn region's base terrain cannot be built on, so the spawn moves to
the next candidate. The clearing within `SpawnClearRadius` stays clear of patches, mountains, and
rivers, but on each region's own base terrain, so its edge can be a coast's water or a swamp's Mud.
Starter fields keep their own kind whatever the biome.

**Pump spots.** When no seen water is left to try within 160 of the HQ, the pump also searches
beside the nearest seen shores farther out (`Shores`), offline spots included, so the network
reaches out to one as it does for any far building.

**The fallback wait.** `PlaceExtractor` counts a think toward the wait when the field is beyond the
network, whether or not that think searched (`_reachingOut || !InNetworkReach(field)`).

## Trials

Things tried and left out:

- **Setting aside a plan step whose building has no spot**, so other ready steps go first and it
  comes back after 10 minutes (the "should, not must" idea). On its own, without the pump search,
  it got world 12 bot 1 moving (reached in 25.5 h, its first pump at 19.4 h). With the pump search
  and the fallback fix in, it changed nothing measurable on worlds 6, 12, 24, and 48 (32 runs,
  +0.02 h ± 0.16 h with it, 13 runs exactly the same), and no test case could be built that it
  changes. A world 12 save with every water cell turned to land plays the same with or without it.
  Left out until a world needs it.
- **Burners asking for a known field of their chosen fuel** while burning Wood (in 6-1 they asked
  only for Wood once the Coal mines were gone). This was the first thing tried for 6-1, and it got
  there by hand-harvesting far Coal (19.7 h). With the fallback fix, 6-1 plays the same with or
  without it.
- **A standing Forester counting as Wood in reach** for the Charcoal fallback. 6-1 falls back using
  wild Wood in reach, and it plays the same with or without this.

Replays:

- 12-1: reaches in 14.0 h (12.8 h with the safe zone; stalled without the pump search). Outpost at
  3.95 h, Water Pump beside it at 3.97 h.
- 48-1: reaches in 11.2 h.
- 6-1: falls back to Charcoal at 11.6 h and reaches in 18.1 h (17.3 h with the safe zone; stalled
  at 29.7 h without the fix).

Worlds 1 to 48, bot seeds 1 to 8 (`20261213-153412-bigrun-natural-spawn-final` against
`20261213-124835-bigrun-deep-no-spot`, the safe zone's last run): all 384 reach. Paired over the
384 runs, -0.41 h ± 0.10 h; median 13.16 h to 12.77 h, slowest 25.1 h to 25.9 h (47-5). By world,
the slowest to adapt are 27 (+2.3 h), 39 (+2.2 h), and 23 (+1.9 h), all Forest or Tundra starts;
the fastest are 9, 17, and 7 (about -4 h each). Worlds 6, 12, and 48 move by +0.4 h, -0.3 h, and
+0.3 h.

## Code changes

- `src/Telaelus.Sim/WorldGenerator.cs`: the Grassland overrides go from `BiomeAt` and
  `SiteBiome`; `HasExit` turns down a spawn region whose base terrain cannot be built on; comments
  on the clearing.
- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`: `SearchesFor` adds `Shores` when no water is
  near the HQ; `PlaceExtractor` measures the wait toward a fallback by the field's reach.
- `src/Telaelus.Sim.Tests/WorldGenTests.cs`: the clearing check reads each cell's own biome
  (`AssertOpenClearing`); starter fields skip the biome check; new `Spawn_StandsOnItsRegionsOwnBiome`
  (seed 3, Forest) and `Spawn_MovesOffARegionNothingIsBuiltOn` (seed 2's Ocean, seed 7's Swamp),
  which fail without the change.
- `src/Telaelus.Bots.Tests/NaturalSpawnTests.cs` with fixtures `Fixtures/seed12-far-water.save`
  (12-1 at 1.5 h) and `Fixtures/seed6-coal-beyond.save` (6-1 at 11 h, old code): a Water Pump goes
  up within 2 h, and Coal falls back to Charcoal within 2 h. Each fails without its change.
- Integration scenarios: `perf-walk` moves from seed 2 (its spawn now leaves the sea) to seed 4.
  `showcase` builds on the demo world, whose spawn region is now Forest: it clears that world's
  fields from the town's ground (44 now), and three Water Pumps move to the bay's west shore,
  since the bay now reaches a row further south where they stood.
- Blueprints: world-generation.md (Spawn), terrain.md, buildings.md (the HQ), testing.md
  (`WorldGenTests`, `perf-walk`), bots.md (pump searches, falling back); game-plan.md (where the
  player starts).

## Follow-ups

- The demo save (`assets/saves/demo.save`), the splash image, and the README screenshot were made
  on the old demo world and are not rewritten here.
- World 24 has three of the four slowest runs (24-2 25.2 h, 24-3 25.0 h, 24-1 24.7 h); its clearing
  has a swamp's Mud along one edge.
