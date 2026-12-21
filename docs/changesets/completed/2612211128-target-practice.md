# Target Practice and the Mode Key

- Status: Implemented
- Id: 2612211128-target-practice
- Depends-on: 2612211007-flight-input

## Summary

Keep the debug target that was used to judge ship size: a Patrol that flies a fixed box and never
fights, spawned ahead of the player from the control port or a scenario, with its size and speed
adjustable. Add the M key that Flight Input left out, so the mouse mode can be switched in flight.

## Motivation

Judging how big and how fast an enemy should be is impossible while it evades: attention goes to
its maneuvers, not to whether it can be seen and hit. A target that flies straight for 10 s,
turns, and flies on gives a steady thing to aim at. Played at three times a Patrol's size and
200 m/s, it showed the size and speed that feel right, which the next changeset (Ship Scale)
builds on. It stays useful whenever ships, the HUD, or the guns change, so it is kept as a debug
tool, not part of normal play.

Flight Input decided against a mode key (its OQ5), leaving the mode to the settings file until an
Options screen exists. Trying Direct with a real mouse against Stick on a trackpad means editing
that file between flights; a key makes the comparison immediate.

## Design

### 1. The practice target (`TargetPractice`, in the sim)

- **Spawning:** `StarSystem.SpawnPracticeTarget(scale, distance, speedShare)` puts a one-ship
  Patrol `distance` ahead of the player's ship on its heading, facing that way, moving at its
  speed. Its type is a Patrol with the hull box and the drawn model scaled by `scale`
  (`ShipDef.ModelScale`, new, 1 for every other ship) and a 300 hull, so it takes a long string of
  hits (`TargetPractice.Def`).
- **The box:** it flies straight along its heading for 10 s (`LegSeconds`), turns 90° (a yaw round
  the up it was spawned with), and on round, at `speedShare` of its top speed. It still bends round
  rocks and planets (`AiPilot.Avoid`). Its behavior tree never ticks and it never fires, so a hit's
  grudge changes nothing. `AiShip.Practice` marks it; it is not saved.
- **Speed:** `StarSystem.SetPracticeSpeed(share)` sets every practice target's share.
- **Destroyed**, it goes the way of any spawned ship; spawn another.

### 2. Commands and keys

- The scenario (and control port) command `targetPractice` `{ scale?, ahead?, speed? }`: defaults
  1, 1000 m, and 0.5. It shows "Target practice: a Patrol x3 at 50% speed (keys 1 to 0 set it)".
  Several may be spawned to compare sizes side by side.
- **Keys 1 to 9 and 0** in flight set every practice target to 10% to 90% of its top speed, and 0
  to 100%, with a message: "Target speed 30% (120 m/s)". With no practice target they do nothing.

### 3. The mode key

- **M** in flight switches the mouse between Stick and Direct, saves the choice to the flight
  settings (as editing the file would), recenters the stick, and shows "Mouse: Stick" or "Mouse:
  Direct". It is on the controls line. Riding along, it does nothing.

## Code changes

- `Telaelus.Sim.Space`: `TargetPractice` (new), `AiShip.Practice`, `ShipDef.ModelScale`,
  `StarSystem.SpawnPracticeTarget` and `SetPracticeSpeed`, the practice step in `StepPatrols`.
- `Telaelus.Presentation`: `SpaceView` draws an AI ship at its `ModelScale`; `GameRoot` keys 1 to
  0 and M; `FlightHud`'s controls line; `UserSettings` saving the mode.
- `Telaelus.Testing`: `targetPractice` (command, executor, schema).

## Blueprint updates

- `space.md`: "Target practice" (debug), `ModelScale`, the M key and the number keys in the
  controls; `testing.md`: the `targetPractice` command and the tests.

## Open questions

None.

## Decided in review

- **OQ1, the number keys:** only for target practice for now; revisit when a feature wants them.
- **OQ2, M saves at once:** the next game starts in the mode last used; the settings file stays the place for the stick's numbers.

## Verification

- Sim tests: a practice target spawned ahead at its speed share; flying straight, then turning
  90° after 10 s and back near its start after four legs; never firing or changing goal after a
  hit; its hull box and `ModelScale` scaled; the speed share set on every practice target.
- Integration: a `target-practice` scenario: spawned at x3 on its first leg, key 3 setting 30%
  (120 m/s), its second leg after 10 s; M switching the mode (the snapshot's `space.stick.mode`)
  and back.
- By hand: spawn x1, x2, x3 side by side; try M with a mouse and with the trackpad.

## Implementation notes

- The practice target first flew blind and would have ploughed through a field, so it bends round
  rocks and planets with `AiPilot.Avoid` like every AI ship; the design says so.
- `TargetPractice.Leg` (new) counts legs, because a scenario cannot know the player's heading
  after `moveShip`: the scenario checks leg 1, then leg 2 after 10 s.
- The snapshot gains `space.practice` (id, scale, speed share, speed, leg, heading, hull).
- The spawn message reads "Target practice: a Patrol x3 at 50% speed (keys 1 to 0 set it)".
- The controls line gains "M mouse mode"; it still fits at 1280 by 720.
- The test checking the box closes allows 600 m from the start after four legs: the turns cut
  each corner, so it ends short of where it began.
- Tests: sim 778, bots 158, integration 129, all passing; the headless check is clean.
