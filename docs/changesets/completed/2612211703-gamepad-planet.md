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
- **Stick walking** re-aims through `Simulation.WalkTo` (no sim change), also whenever the walk has
  ended (blocked, or the point reached), so pushing into a wall keeps trying as the stick turns.
  The view's directions come from the camera's basis, flattened on the ground.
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
