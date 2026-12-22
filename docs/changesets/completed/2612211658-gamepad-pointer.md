# Gamepad Pointer

- Status: Implemented
- Id: 2612211658-gamepad-pointer
- Depends-on: 2612211633-input-actions
- Part of: 2612211710-gamepad-play.md (part 1 of 3; the design is there)

## Summary

The first part of Gamepad Play: the device in use, the controller's pointer, the main menu and
dialogs with a controller, labels by device, and the Gamepad settings. Sections 1, 2, the menus
rows of 5, the label rule of 6, and 8 of the plan. Walking, zoom and pan, and the planet's buttons
come in part 2; flight and rumble in part 3.

## Decided in review

See "Decided in review" in 2612211710-gamepad-play.md (the right stick is the pointer everywhere; the left
stick scrolls in menus; three parts).

## Implementation notes

- **`InputDevice`** (presentation) tracks the device in use from every input event, seen first by
  the pointer node (the root window's last child). The pointer's own mouse events carry
  `InputDevice.PointerDevice` (4242), so they never switch the device and never match the mouse
  bindings (`fire`, `zoom_in`, `zoom_out`, all on device 0).
- **`GamepadPointer`** moves the real cursor (`Viewport.WarpMouse`) and also sends a mouse motion
  through `Input` (headless has no cursor to warp). Its position is the last mouse motion it saw,
  by the mouse or the stick, since a motion pushed straight to the viewport (as the scenario
  `hoverUi` does) does not move Godot's own mouse position.
- **A new `pointer` context** (the main menu, modals, the planet) and an exact comparison of
  bindings in the conflict check: the label "Left stick" names both up and left, which the
  label-based check took for one binding.
- **Godot's `ui_` actions** lose their controller events at launch, so the d-pad and sticks do not
  move focus or change a focused slider while the pointer is in use.
- **`menu`** is bound to Start and B as well as Esc; with the controller in use its label is
  "Start". `confirm` gets no controller binding: A clicks what the pointer is on.
- **All five Gamepad settings** are in Options now; Flight sensitivity, Invert Y-axis (flight), and
  Vibration are read once part 3 lands.
- **Scenario commands** `pad`, `padDown`, `padUp`, and `padStick`; snapshot `device`, `pointer`,
  and the Options screen's `scrolled`; the `gamepad-menus` scenario. The `options` scenario
  expects the Gamepad rows in Controls, and `input` the menu's new bindings.
- Not yet checked with a real controller by hand: the scenario injects controller events through
  `Input`, and passes headless and windowed.

## Revised in play-testing

The pointer moved to the left stick and scrolling to the right (see "Revised in play-testing" in
`2612211710-gamepad-play`).
