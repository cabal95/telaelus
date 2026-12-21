# Clock-only away time in scenarios

- Status: Implemented
- Id: 2612201658-clock-only-away-time
- Depends-on: 2612201638-hold-and-upgrades

## Summary

`advanceSpaceTime` gains a `clockOnly` option that counts the time as passed in space without
stepping the system, and the `away-time` scenario uses it. The scenario drops from about 68 s to a
few seconds and no longer runs past the integration tests' 60 s limit.

## Motivation

`away-time` tests that a planet catches up on the time the player was away, up to the 1,800 s cap.
To be away that long it steps 2,400 s of space, about 72,000 ticks, each about 1.1 ms of Box3D work
for seed 1's 370 drifting, spinning rocks (single-threaded; substeps make no difference). The
2,100 s jump is one frame of about 54 s, and the whole scenario takes about 68 s on its own, so it
passes or times out depending on the machine's load. The rocks' motion is not what the test checks.

## Design

- **`Session.AdvanceClock(seconds)`** (debug, in space only): adds that many ticks to the session's
  clock without stepping anything. The planets' away time grows with it (it is the clock less the
  tick each was left at); the ship, rocks, cruise drive, and stations stay as they were.
- **`advanceSpaceTime` `{ seconds, clockOnly? }`:** with `clockOnly: true` it calls
  `AdvanceClock`; without it, it steps the game as before.
- **`away-time`** uses `clockOnly` for both of its jumps (300 s and 2,100 s). `cruise` and
  `outposts` keep stepping (the cruise one tests motion).
- A way to remove or freeze rocks in tests is left for the changeset that adds firing, which will
  know what it needs.

## Code changes

- `Telaelus.Sim.Sessions`: `Session.AdvanceClock`.
- `Telaelus/Testing`: the `clockOnly` option in `ScenarioCommand` and `CommandExecutor`; the
  schema.
- `away-time.json`.

## Blueprint updates

- testing.md: the option.
- space.md: `AdvanceClock` beside the session's clock.

## Verification

- A sim test: `AdvanceClock` in space raises the away time by that much and moves nothing; on the
  planet it throws.
- `away-time` passes, in a few seconds; the integration tests and the headless check.

### Results

- Sim tests: 657 pass (1 new in `SessionTests`). Integration tests: 113 pass. The headless check's
  stderr is empty.
- `away-time` runs all 58 steps and passes its 19 checks in about 2 s headless (from about 68 s);
  its worst frame is 22 ms (from about 54 s).
