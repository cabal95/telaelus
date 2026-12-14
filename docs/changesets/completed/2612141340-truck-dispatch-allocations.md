# Allocation-free truck dispatch and extractor step

- Status: Implemented
- Id: 2612141340-truck-dispatch-allocations
- Depends-on: 2612141256-split-extractor-work

## Summary

Truck dispatch and the extractor step stop allocating on every tick. Play is unchanged, command
for command; bot runs get back their speed from before the reach and split changes.

## Motivation

Big bot runs had slowed. Most of the slowdown seen during the day was the machine: the same code
ran 6.5 times slower while other work shared it, and ran at normal speed once it was quiet. Run
back to back on a quiet machine (seeds 1 to 48, bot seed 1), the code was still slower:

| Commit | Think s per game hour | Sim s per game hour | Think and sim per run |
|---|---|---|---|
| 31a44f8 (the `20261213-155503-bigrun` batch) | 1.59 | 1.74 | 45.9 s |
| 7004424 (collector and hub reach) | 1.87 | 2.22 | 50.7 s |
| 2c64163 (split extractor work) | 2.06 | 2.67 | 58.2 s |

The process allocated 1,354 GB in a 48-run batch, up from 753 GB, and almost all of the growth
was in `StepTrucks`, inside `TryDispatch`. Every parked truck runs `TryDispatch` on every tick.
Each call made a new list, dictionary, and set, and asked `TruckFor` (a `List.Find` with a
capturing lambda) of every collector. The split's per-resource full check
(`Output.Values.Any(...)` with a capturing lambda) added a closure and a boxed enumerator per
collector per call, taking a call from about 1.6 KB to 4 KB. With 20 runs in parallel, that
allocation rate (about 7.5 GB/s) cost far more than the GC pauses themselves (11 s of a 181 s
batch).

## Design

- `TryDispatch` keeps its candidate list, room dictionary, and served set as fields of the
  simulation and clears them at the start of each call. It sorts its candidates only when there
  are two or more (sorting fewer changes nothing).
- `TruckFor` is a loop over the trucks, not `List.Find` with a lambda.
- The full check for dispatch is a loop over the buffer (`AnyAtLimit`), not LINQ.
- `StepExtractor` marks its active types in a `stackalloc` span instead of a new list.

Nothing else changes: the same trucks take the same jobs in the same order, and extractors work
the same types.

## Trials

On seeds 1 to 12, bot seed 1, allocation fell from 321 GB to 64 GB (the old commit: 191 GB), with
dispatch alone from 257 GB to 0.2 GB, and the same number of dispatch calls and path searches.

On seeds 1 to 48, bot seed 1, back to back on a quiet machine:

| Build | Wall | Think s per game hour | Sim s per game hour | Think and sim per run |
|---|---|---|---|---|
| 31a44f8 | 160.5 s | 1.65 | 1.81 | 47.6 s |
| This change | 136.8 s | 1.78 | 1.82 | 44.4 s |

`compare` against the same seeds before this change: 48 of 48 runs played exactly as before (same
commands).

## Code changes

- `src/Telaelus.Sim/SimulationTrucks.cs`: `TryDispatch`'s kept working lists, `SortCandidates`,
  `AnyAtLimit`, and `TruckFor` as a loop.
- `src/Telaelus.Sim/Simulation.cs`: `StepExtractor` without a list.
- No blueprint changes: no behavior changes.
