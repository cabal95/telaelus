# Flight Input

- Status: Implemented
- Id: 2612211007-flight-input
- Depends-on: 2612210819-ride-along

## Summary

The mouse gains a second way to turn the ship, made the default: a **virtual stick**. Mouse (or
trackpad) motion moves a pointer inside a circle at the screen's center, the pointer stays where
it is left, and its offset from the center is a held turn rate. A trackpad holds a steady turn by
placing the pointer once and lifting the finger. Near the center is a **centering zone**: a small
nudge there still turns the ship, then the pointer drifts slowly back to the center, so small
corrections end by themselves and a stroke back into the zone stops a turn. Today's turning, where
motion in a frame is the turn and stillness is no turn, stays as the **Direct** option, chosen in
the user's settings (the future Options screen; until then the settings file), with the stick's
size, centering zone, and curve. The HUD draws the circle, the zone, and the pointer in Stick
mode. Only input changes: `ShipIntent.Turn` and the flight model are as they are.

## Motivation

The player flies on a trackpad and cannot follow an AI ship in a fight. Turning comes from mouse
motion: `GameRoot.FlightInput` adds each motion event's `Relative` to `_mouseLook`, and
`ReadShipIntent` turns it into `ShipIntent.Turn` at `MouseTurn` (0.02 of full deflection per
pixel) and clears it each sim tick. At the 30 Hz tick, a full-rate turn (the Scout's 1.6 rad/s)
needs 50 pixels of motion every tick, about 1,500 pixels a second, kept up for as long as the turn
lasts. A mouse can do that with a long sweep; a trackpad cannot, because each stroke ends at the
pad's edge and the turn stops while the finger is lifted and put back. Following a Patrol through
a 4 s break means several strokes, and the turn rate stutters between them.

The current turning was chosen because it flies well outside a fight: the ship goes where the
hand goes, and letting go stops it. That still holds, so it stays as an option. In a fight the
need is different: a steady turn held for seconds, and fine corrections near the center to settle
the nose on a target. `docs/changesets/dogfight-tuning.md` makes AI ships easier to follow (slower
turns, straight stretches, a match-speed key); this changeset makes the player's own turns
holdable. Its OQ3 left this to its own changeset, after research.

## Research: how space games take turning input

### Relative mouse (Telaelus today; Elite Dangerous's "relative mouse" option)

Mouse motion in a frame is a turn rate for that frame; no motion, no turn. Elite Dangerous offers
it per axis (relative mouse for X and Y, with a relative rate and a deadzone), and players often
turn it on for supercruise and landing.

- Calm flight: excellent. Point and go, no drift, nothing to recenter; feels like a mouse-look
  camera.
- Fighting: a sustained turn needs continuous motion. A mouse sweeps, lifts, and sweeps again;
  a trackpad strokes and runs out of pad. Fine aim is good (small motion, small turn).
- Trackpad: poor for held turns, good for small corrections.

### Virtual stick (Elite Dangerous's default mouse, Star Citizen's VJoy)

A pointer (Elite's "mouse widget", Star Citizen's VJoy circle) moves with the mouse inside a
circle; its offset from the center is the turn rate, held until the pointer moves. Both have a
deadzone at the center (Star Citizen's defaults to 4.5% of the range, with an option to draw it)
and a range setting. Neither returns the pointer to the center by itself; a key or a stroke back
does. Star Citizen adds response curves; Elite has a curve ("power") and an optional yaw into
roll.

- Fighting: good. A held turn is a held pointer, the rate is visible on the HUD, and the curve
  gives fine rates near the center for settling the nose. The cost is that stopping a turn is an
  act (move back to the center), and players new to it overshoot until they learn to read the
  pointer.
- Calm flight: fine once learned; small drifts from a pointer left just past the deadzone are the
  common complaint, which the deadzone and a recenter key answer.
- Trackpad: the best of the mouse schemes. One stroke sets a turn; lifting the finger keeps it.
  It also survives the Windows touchpad's "ignore the pad while typing" behavior (on by default
  at the middle sensitivity setting): a turn set before pressing W carries on while the pad is
  briefly ignored, where relative turning simply stops.

### Mouse aim, the ship turns to the cursor (Freelancer, Everspace, War Thunder's instructor)

The cursor is a direction in the world (or on the screen); an autopilot turns the ship's nose
toward it. Freelancer flew this way with a key to toggle mouse flight, and its guns were gimballed
to fire at the cursor. Everspace offers a floating reticle and a centered one, and its developers
recommend the centered one to players who struggle. The aim point and the nose are two different
things, so the HUD shows both.

- Fighting: the easiest for aiming. The player points at the target; the autopilot does the
  flying, turning at full rate when far off and settling smoothly when close.
- Calm flight: good for steering to a point; the ship's response feels indirect, and rolling or
  flying one way while looking another needs extra keys.
- Trackpad: good, since aiming a cursor is what a trackpad does well.
- Cost for Telaelus: a nose-following controller for the player (the AI's `AiPilot` steers this
  way already, so it could serve), a cursor that is a world direction in both views, and
  Telaelus's lasers fire along the nose, so the cursor is not where shots go until the nose
  arrives. That is a larger change than this one, and it changes the feel of flying, not only of
  input.

### Gamepad sticks (every console space game)

The right (or left) stick is a turn rate: its deflection, past a radial deadzone, through a
response curve (often an exponent of 1.5 to 3, or a "dual zone" with a slow inner part), times
the turn rate. Many games add aim assist or slow the turn near a target. The stick springs back,
so releasing it stops the turn: a virtual stick with a self-centering spring.

- Telaelus has no gamepad support. A physical stick's response curve is the same math the
  virtual stick's, so it can join later through the same code, with a real deadzone of its own in
  front of it.

### How games let players switch

- In the settings: Elite and Star Citizen set the scheme, deadzone, range, and curves in their
  options, per axis.
- In flight: Freelancer toggled mouse flight with a key; Star Citizen players bind a key that
  toggles VJoy and relative modes; Elite players use binds or scripts to switch relative mouse on
  for supercruise. Switching in flight is common because the best scheme differs by activity:
  stick for fights, relative for calm flight and docking.
- Free look (a held key that turns the camera, not the ship) is everywhere and is separate from
  turning; Telaelus has none and this changeset adds none.

### What this means for Telaelus

- The flight model already asks for a turn rate and eases into it (`StarSystem.Fly`, four ticks
  to reach the asked rate, capped by the angular acceleration), so a virtual stick maps onto it
  directly: the pointer is the rate.
- A virtual stick fixes the trackpad's held turn without changing how the ship flies or how guns
  aim, so it is the smallest change that answers the problem. Relative turning stays for those who
  prefer it. Mouse aim is not wanted (OQ3).
- A mouse or trackpad never rests off center by accident the way a worn physical stick does, so
  it needs no true deadzone. What the center does need is a way for small corrections to end by
  themselves; a slow drift back to the center inside a small zone gives that without taking away
  the held turn outside it.

## Design

### 1. Two mouse modes

- **Stick** (the default): mouse motion moves the stick, a point in a unit disc. Each motion
  event adds `Relative / StickTravel` to it (screen down is pitch down; X is yaw), then the point
  is clamped to the disc. `StickTravel` (300 pixels of motion for full deflection, a setting) is in
  input pixels, not screen pixels, so it feels the same at any window size. Each sim tick the
  turn's pitch and yaw come from the stick through the curve (2). Outside the centering zone (3)
  the stick stays where it was left.
- **Direct:** today's turning, unchanged: motion since the last tick times `MouseTurn` (0.02 a
  pixel), scaled by `directSensitivity`.
- The mode is chosen in the settings (5), not by a key in flight.
- In both, the arrow keys add their full deflection to the mouse's as now, clamped to 1; Q and E
  roll. The left button fires along the nose in both (the stick is not an aim point).

### 2. The curve

The stick's offset `s` (length 0 to 1) becomes a turn of the same direction and length

    |t| = |s| ^ curve

with `curve` 1.6 (a setting). There is no deadzone: any offset turns the ship. The curve gives
fine rates near the center: at the centering zone's edge (0.15) the ship turns at about 5% of its
rate (4°/s for the Scout), a quarter of the way out at 11% (10°/s), half way at 33%, and at the
edge at full rate. It is applied to the length, so a diagonal turn is shaped as a straight one.
Pitch and yaw then go to `ShipIntent.Turn` as now, and the flight model's clamp and easing are
unchanged. The curve is one static function (`FlightStick.Shape`), which a gamepad changeset can
use after its own deadzone.

### 3. The centering zone

Inside a small circle at the center (`stickCenterZone`, 0.15 of the radius) the stick **drifts
back to the center** at a steady speed, the zone's radius in `stickCenterSeconds` (1.5 s), so a
pointer at the zone's edge is back at the center 1.5 s later. Outside the zone it does not drift.

- **A nudge** inside the zone turns the ship a little and ends by itself: a nudge to the zone's
  edge turns the nose about 2.5° in all as the turn fades to nothing. Repeated small strokes walk
  the nose onto a target and leave it there.
- **Holding a turn:** move the pointer out past the zone and leave it. On a trackpad, one stroke
  and lift.
- **Stopping:** stroke back into the zone; the drift finishes the job. Reaching the center is not
  needed, so stopping does not need a precise stroke.
- The drift runs each frame whether or not the mouse moves; motion adds to the stick on top of
  it, so a hand holding the pointer inside the zone against the drift keeps a small turn.
- **The stick recenters at once** when flight input stops reaching the ship or the ship stops
  flying free: a dialog opens (the game menu), riding along starts, the cruise drive engages,
  docking or landing begins, or the ship leaves space. So a pointer left out never turns the ship
  on its own when control comes back.

### 4. Choosing the mode

There are no flight keys for the mouse in this changeset: no in-flight mode switch and no recenter
key (the centering zone makes one unneeded). The mode is a setting. The Options screen, when it is
built, shows it under a Flight heading with the other settings below; until then it is chosen in
the settings file. The game reads the settings when it starts.

### 5. Settings

`UserSettings` (`user://settings.cfg`) gains a `flight` section:

| Setting | Default | Range |
|---|---|---|
| `mouseMode` | `stick` | `stick`, `direct` |
| `stickTravel` (pixels of motion for full deflection) | 300 | 100 to 1,000 |
| `stickCenterZone` (share of the radius) | 0.15 | 0 to 0.4 |
| `stickCenterSeconds` (drift from the zone's edge to the center) | 1.5 | 0.25 to 5 |
| `stickCurve` (exponent) | 1.6 | 1 to 3 |
| `directSensitivity` (scales `MouseTurn`) | 1 | 0.25 to 4 |
| `invertPitch` | false | |

A value out of its range is clamped into it; a missing one takes its default. As for the trainer
setting, test runs never read or write the file: they start with the defaults and set the mode
and the stick by command.

### 6. The HUD cue

In Stick mode, in both views, `FlightHud` draws round the reticle:

- **the stick circle:** a thin ring at the full deflection radius (0.18 of the screen's height,
  about 130 pixels at 720 lines), dim; and the centering zone as a fainter small ring;
- **the pointer:** a small chevron at the stick's place in the circle, in the accent color,
  pointing away from the center, with a faint line from the center to it while it is outside the
  centering zone, so the held turn reads at a glance;
- inside the zone the pointer is a dim dot (it is drifting home) and the line is hidden; at the
  center it sits on the reticle.

The circle is drawn on screen axes, so the pointer's place is where the nose is going. In Direct
mode none of it is drawn (the HUD is as now). While riding along nothing is drawn. The controls
line is unchanged.

## Code changes

- `Telaelus.Presentation.Space`: a new `FlightStick` (the stick's point, motion in, the
  centering drift, recenter, and the static `Shape`), and its rings and pointer in `FlightHud`.
- `Telaelus.Presentation`: `GameRoot` (`FlightInput` feeds the stick or `_mouseLook` by mode;
  the drift each frame; `ReadShipIntent` takes the stick's shaped turn in Stick mode; recentering
  when input stops reaching the ship), `UserSettings` (the `flight` section, clamped on read).
- `Telaelus.Testing`: a scenario command `flightStick` `{ mode?, x?, y?, center? }` that sets the
  mode and puts the stick at a point (injected mouse motion is not used in windowed runs, so the
  stick is set directly, as `BuildController.PointerOverride` sets the build pointer); and
  `space.stick` in the snapshot (`mode`, `x`, `y`, and the shaped `turn`), with `space.spin`
  (the player's ship's spin, rad/s in its own frame) if the snapshot does not already carry it.
- No sim changes: `ShipIntent` and `StarSystem.Fly` are unchanged.

## Blueprint updates

- `space.md`: "The space views" (the stick ring, the centering zone, and the pointer in
  `FlightHud`), and "Controls" (the mouse: Stick, the default, a held turn from the pointer's
  offset through its curve, drifting back to the center inside the centering zone; Direct,
  motion as the turn; the mode a setting; when the stick recenters itself). "The ship and the
  flight model" is unchanged.
- `presentation.md`: `UserSettings`'s `flight` section.
- `testing.md`: `flightStick`, `space.stick`, `space.spin`, and the new scenario.

## Open questions

None.

## Decided in review

- **OQ1, the default:** Stick, for a new player and in tests.
- **OQ2, settings before an Options screen:** in the settings file only; the Options screen is
  its own changeset and shows them under a Flight heading.
- **OQ3, mouse aim (the ship turns to a cursor):** rejected.
- **OQ4, the center:** no deadzone and no return spring over the whole disc. Instead a centering
  zone: a small inner ring where an offset still turns the ship and the pointer drifts slowly back
  to the center. A mouse or trackpad needs no true deadzone; a gamepad, when it comes, drops the
  on-screen stick and uses a real deadzone on its physical sticks.
- **OQ5, keys:** none for now. The mode switch is gated behind the future Options screen, and the
  centering zone makes a recenter key unneeded.
- **OQ6, gamepad:** its own changeset.
- **OQ7, travel and radius defaults:** 300 pixels for full deflection and a ring of 0.18 of the
  screen height are starting values, kept as settings and tuned by hand on the trackpad and a
  mouse while implementing; any change is recorded in the implementation notes. The centering
  zone's size and drift time are tuned the same way.

## Verification

- A new integration scenario, `flight-stick`:
  - launch; `flightStick` `{ x: 0.5, y: 0 }`, wait 2 s with no other input: `space.stick` is
    still at 0.5 (no drift outside the zone), its `turn` is the shaped value (0.33), and
    `space.spin`'s yaw holds steady at 0.33 x 1.6 rad/s (within 5%) across the last second;
  - `flightStick` `{ x: 0.1, y: 0 }` (inside the zone): the ship turns at once, the stick is back
    at the center within 1.0 s (0.1 at the zone's speed of 0.1 a second), and the spin settles to
    0 shortly after;
  - `flightStick` `{ center: true }` from a held turn: the spin settles to 0 within 0.5 s;
  - `flightStick` `{ mode: "direct" }`: the stick's turn is 0 and the ship does not turn;
  - with a point set outside the zone, opening the game menu and closing it leaves the stick at
    the center; `rideAlong` likewise, and the player's ship gets no turn;
  - screenshots in both views show the rings and the pointer, and none in Direct mode.
- The existing `ride-along`, `lasers`, `arena`, and flight scenarios still pass (Stick at the
  center gives no turn, so scripted flights are unchanged).
- `FlightStick.Shape` and the drift are checked through the scenario's snapshot (half way, inside
  the zone, a diagonal's length); there is no engine-free test project for presentation code.
- Settings: a scenario cannot read the file, so the file's `flight` section (read, defaults for
  missing values, clamping) is checked by hand once: set `mouseMode = "direct"` and an
  out-of-range `stickCurve`, start the game, and fly.
- By hand, on the trackpad: chase a Patrol through a break with one stroke held; settle the nose
  on a target with small nudges inside the zone and watch them fade. On a mouse: the same, to see
  that Stick suits both.

## Implementation notes

- `FlightStick` (`Presentation/Space/FlightStick.cs`) holds the mode, the settings
  (`FlightSettings`, clamped on construction), the stick's point, and Direct mode's motion;
  `TakeTurn` gives each tick's turn (pitch inverted when set). `GameRoot.Stick` is public for the
  scenario command and the snapshot. The cue is a `StickCue` control in `FlightHud`, drawn in
  units of the ring's radius (its scale), so its line widths are divided by the scale.
- Recentering uses a new `GameRoot.Steerable` (not cruising, not docking or docked) rather than
  `FlyingFree`: `FlyingFree` is false while the cruise drive charges, and a charge is when the
  player aims the nose to lock a point, so centering then would have taken the stick away.
- The stick drifts by the frame's real delta, not by sim ticks, so a dialog's pause or a scenario
  `pause` stops it with the frame.
- The snapshot gained `space.spin` (it had no spin before) and `space.stick` with `cue`.
- `flight-stick` checks the point inside the zone on pitch (`y: -0.1`), and takes the Direct
  screenshot before the ride: after a ride ends the player's own readouts (reticle, speed,
  altitude, throttle bar) stay hidden, a Ride Along bug left for its own fix (the `ride-along`
  scenario's last screenshot shows it too).
- No defaults changed from the spec; 300 pixels, the 0.18 ring, the 0.15 zone, 1.5 s, and the
  1.6 curve are still to be tuned by hand on the trackpad.
- Verified: `flight-stick` windowed (screenshots: the ring, zone, and chevron in the cockpit and
  outside views, the dim dot inside the zone, none in Direct mode); the sim tests (773 passed),
  the Bots tests (158), the integration suite (127), and the headless check (no stderr).
