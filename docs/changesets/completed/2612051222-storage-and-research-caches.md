# Storage and Research Caches

- Status: Implemented
- Id: 2612051222-storage-and-research-caches
- Depends-on: 2612050830-long-trip-legs

## Summary

Storage limits and each building family's research speed part are worked out once and kept
until something that sets them changes, instead of being recomputed on every check. Nothing the
player sees changes; bot runs play out identically and the slowest worlds run about 1.6 times
faster.

## Motivation

- Profiling worlds 12 and 24 (`dotnet-trace`, 20 s traces early and late) after
  2612050830-long-trip-legs: `StorageLimit` was the largest single cost, 31% to 33% of run time
  early and 22% late, all of it its own loop. It sums what every online building adds, and truck
  dispatch calls it for every idle truck, every tick, at every collector (`TryDispatch` >
  `LoadFor` > `RoomForTruck` > `RoomFor`), as do collector transfers.
- `ResearchBonusOf`, called by `SpeedPartsOf` for every building every tick, walked every
  completed project each time: 6% to 8%.

## Design

- **Storage limits.** Every per-type limit and the Cargo pool are worked out together, in one pass
  over the buildings, the first time one is asked for, and kept. They are dropped when the
  network is recomputed (the one place a building's online state changes; it runs when a
  building is placed, removed, upgraded, or switched on or off, and after loading), when a Silo's
  resource changes, and when a save loads or the world resets. The pass adds in the same building
  order as before, so every limit is the same number.
- **Research parts.** `ResearchBonusOf` keeps each family's answer once worked out. The kept
  answers are dropped when a project completes (by research or `Debug`), when research resets,
  and when a save loads.

## Code changes

- `src/Telaelus.Sim/SimulationStorage.cs`: the kept limits and Cargo pool, `KnowStorageLimits`,
  `StorageChanged`; `StorageLimit` and `CargoPool` read them; `SetSiloResource` drops them.
- `src/Telaelus.Sim/SimulationNetwork.cs`: `RecomputeNetwork` drops them.
- `src/Telaelus.Sim/SimulationWorld.cs`, `src/Telaelus.Sim/SimulationSave.cs`: a reset and a load
  drop the kept limits; a load drops the kept research parts.
- `src/Telaelus.Sim/SimulationResearch.cs`: the kept research parts and `ResearchedChanged`, called
  wherever a project completes or research resets.

## Blueprint updates

- `docs/blueprints/resources.md`: limits are worked out once and kept until what sets them changes.
- `docs/blueprints/buildings.md` (speed parts): the research part is kept until research changes.
- `docs/blueprints/bots.md`: the run time measured after this change, and that runs slow each
  other down when twelve run at once.

## Verification

- `dotnet test src/Telaelus.Sim.Tests`, `src/Telaelus.Bots.Tests`, and
  `src/Telaelus.Integration.Tests` pass.
- The 24-world batch side by side with 2612050830-long-trip-legs plays all 24 runs identically
  (same commands, same game times), so behaviour is unchanged.
- Single worlds run alone, alternating builds, two runs each: world 24 86 s to 54 s (1.6 times),
  world 12 44 s to 28 s (1.6 times), world 2 35 s to 27 s (1.3 times), world 19 32 s to 30 s.
- The full run (12 threads): 152 s against 205 s for 2612050830-long-trip-legs measured the same
  hour. Twelve runs at once slow each other down three to four times, so the batch's own core
  seconds moved little (1,771 against 1,651, within the noise seen between batches today).
- A re-profile of world 24 no longer shows `StorageLimit` or `ResearchBonusOf`.
