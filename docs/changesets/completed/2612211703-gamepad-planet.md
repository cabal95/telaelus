# Gamepad Planet

- Status: Implemented
- Id: 2612211703-gamepad-planet
- Depends-on: 2612211658-gamepad-pointer
- Part of: 2612211710-gamepad-play.md (part 2 of 3; the design is there)

## Summary

The second part of Gamepad Play: the planet with a controller. Sections 3 and 4, the planet rows
of 5, and the trainer's controller wording from 6. The left stick walks relative to the view;
held, LT zooms and RT pans with it; X harvests, Y lands while scouting, RB opens the build menu, LB
turns the building, the d-pad opens the panels, R3 recenters, and L3 walks to the pointer.

## Decided in review

See "Decided in review" in 2612211710-gamepad-play.md (zoom and pan as triggers held with the left stick; one
walking speed).

## Implementation notes

- **`GameRoot.GamepadWorld`** (`GameRootGamepad.cs`) runs each planet frame after the intent is
  read: the trigger held first keeps the left stick (zoom or pan), else the stick walks. It reads
  nothing, and stops a stick walk, while a modal or the chat line takes the input.
- **Stick walking** first re-aimed `Simulation.WalkTo` a cell and a half ahead; play-testing found it
  chunky (see "Revised in play-testing"). The view's directions come from the camera's basis,
  flattened on the ground.
- **`CameraRig.PanBy`** moves the detached view's center (through `CenterOn`, inside the bounds).
- **A part 1 gap fixed:** `DialogHost` read only keys, so B did not close an in-game dialog and the
  d-pad could not close the panel it opened. It now routes and swallows controller buttons as keys
  (`Dialog.OnKey` takes an `InputEvent`); a stick's motion still reaches the pointer.
- **The trainer** rewrites its steps when the device in use changes, and re-shows the step in hand
  with the new wording (its counters carry on).
- The plan said holding both triggers "does neither"; built as written in its own parenthesis and
  in the review: the one held first keeps the stick. The plan now says so.
- **Scenario** `gamepad-planet`; `input` expects the planet actions' controller labels.
- Not yet checked with a real controller by hand.

## Revised in play-testing

Walking with the stick felt "like always pushing slightly into a wall". Each re-aim (about eight a
second) planned a grid path whose first point is a cell center, so the player veered toward a cell
center before heading on. The stick now steers directly instead: a sim change, against the plan's
"no sim change".

- `PlayerIntent.Move`, the way the player is steered (its direction only). `Simulation.SteerPlayer`
  moves the player straight at their speed on that ground, keeping `SteerMargin` (0.25) from ground
  they cannot stand on and sliding along it (the step along x alone, then z alone); steering ends a
  walk to a point. While scouting it flies the ship anywhere on the map. The stick no longer routes
  round buildings by itself: the player steers round them.
- Sim tests `SteeringTests` (straight at the speed, the heading, ending a walk, stopping short of a
  building, sliding along it, never entering the fog). `gamepad-planet` checks the walk to the
  thousandth: 6 units along the diagonal in a second.
- Later the sticks swapped: the right stick walks, zooms, and pans, and the left stick is the
  pointer (see "Revised in play-testing" in `2612211710-gamepad-play`).
