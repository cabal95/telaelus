# Player Blueprint

## Overview

The player is a character the user walks around the planet surface, by clicking where to go, to
explore, harvest by hand, and place buildings. This blueprint covers the player's simulation state, movement, input, and its
on-screen character and camera.

## Current state

### State and movement

- The simulation holds a `Player` with a world `Position` and a `Speed` (6 units per second). The
  player spawns at the bounded map's center, `(32, 0, 32)`, or at a generated world's spawn point
  (see world-generation.md).
- **While scouting** a planet with no base (space.md) the player is the ship: `WalkTo` plans a
  straight flight to the point itself (`PlanFlight`), over any terrain and into the fog, and each
  tick the ship flies along it at `ScoutSpeed` (12 units a second, twice walking, no terrain or
  road speeds), seeing 1.5 times as far (`Sight`); it stops at the edge of a bounded map. The rest
  of this section is walking on foot.
- **Walking** is a command: `Simulation.WalkTo(x, z)` sends the player to a world point and
  `StopWalking()` stops them (`SimulationWalking.cs`). The player holds the `Target` asked for, the
  `Path` still to walk (the last point is the `Destination`), `Walking`, and the `Heading` moved this
  tick (zero when standing).
- **The path** is the trucks' A* (buildings.md, Paths) with the player's rule: a cell is passable
  when it is in bounds, its chunk exists, it is **explored**, and it is walkable. So a path never
  crosses the fog and never shows what lies under it. A target in a reachable cell ends on the
  point itself. A target on something standing on walkable ground (a building, a field, a
  blocking feature) ends beside it, on the side nearest by path: a 4-direction flood over the
  explored, unwalkable cells on walkable ground from the target's cell finds the blocked area
  (`BlockedArea`, up to `MaxBlockedFlood`, 1,024 cells), and the search ends on the first passable
  cell sharing an edge with it, its estimate the octile distance to the area's bounds widened by
  one cell. When no goal cell can be reached (a target on water, lava, a mountain, beyond the
  map's edge, under the fog, in an area past the flood limit, or on ground no path joins), the
  walk ends on the **reachable cell nearest the target**: the cell of the player's walk region
  (see Walk regions) with the least octile distance to the target cell, found by scanning square
  rings outward from it up to 1,024 fine cells (`NearestInRegion`; ties to the cell nearer the
  player, then the lower z, then the lower x), and the search runs to that one cell. Past 1,024
  cells, or with the player on no region, the search runs as for a reachable target and ends on
  the cell it found nearest the goal. With no step to take, `WalkTo` returns false and the
  player stays. Any of these searches that runs out on a trip whose ends are joined is finished
  by legs (buildings.md, Paths), so a far click walks all the way.
- **Walk regions** (`WalkRegions`, in `Planets/Paths`) label every fine cell the player can walk so that two
  cells share a region exactly when a path joins them, ignoring the search limit (steps never cut
  corners, so regions are 4-connected). Labels live per chunk, with a union-find over label
  numbers. Opening cells (exploring a map cell, a chunk generated with fog off, a building or a
  used-up field removed, a bridge built) labels them and joins their neighbours. Closing cells (a
  building placed, a field added, a bridge removed) clears their labels, then checks that the
  labelled cells just round them that shared a region still join within 24 fine cells; when that
  cannot be shown the labels are stale. Stale labels are rebuilt with one flood over every
  walkable, explored cell the next time a region is asked for; a world reset, loading, clearing
  roads, and `Debug` terrain or feature edits mark them stale. Regions are derived, never saved.
- **Each tick** (before revealing, see simulation.md) the player moves along the path at `Speed`
  times the speed multiplier of the cell under them at the tick's start: the road speed 1.5 on a
  road or bridge, else the terrain's (Sand and Snow 0.75, Mud 0.6, others 1; see terrain.md). A
  river bank moves at its terrain's speed. When the next point's cell is no longer walkable (a
  building placed across the path), the path is planned again once that tick.
- **On arriving** the walk ends, unless it ended short of a target under the fog and the walk has
  explored more since it was planned: then it is planned again, so a click into the fog keeps
  the player walking into it as it clears.
- Teleporting (`Debug.TeleportPlayer`), a world reset, and loading a save stop a walk; a walk is
  not saved.
- **On a landing to scout** (`ArriveScouting`, space.md) the walk stops and the ship hovers over
  the spawn. On deploying an Outpost Kit the player stands beside its new Landing Pad.
- **After a landing** (`Simulation.LandShip(shipyardId)`, from the session; space.md) the walk
  stops and the player stands on the walkable cell beside the Shipyard the ship launched from
  (`IsBeside`) nearest the middle of its front, or beside the HQ when that Shipyard is gone or the
  game started in space.
- Walkability (see terrain.md) blocks water, lava, mountains, river channels, resource fields (all
  their fine cells, until depleted), and buildings.

### Input

- **A right click, or a left click with Ctrl, over the world walks** the player to the ground
  under the pointer. It is the same press that pans the camera: released before the pointer has
  moved more than 4 pixels it is a click and walks (`GameRoot._Input`, through
  `BuildController.PointerGround`); past that it is a drag and pans. On a building or a field it
  walks to the ground beside it nearest by path; on water, to the reachable ground nearest the
  click. It walks in build mode too, and leaves an open
  panel open. A press over a panel, a modal, or the top bar never walks.
- A left click (no Ctrl) never walks: on a building or field it opens its panel, on open ground
  it closes an open side panel, and in build mode it places.
- There are no movement keys. The trainer (presentation.md) teaches these controls in play,
  worded for the device in use (input.md).
- **A controller's right stick steers** the player where it points, relative to the view (up is
  away from the camera; `GameRoot.GamepadWorld`, input.md), through `PlayerIntent.Move`: only its
  direction counts, so the player moves at their one speed (times the ground's speed, as a walk).
  Each tick the sim moves them straight that way (`SteerPlayer`), keeping `SteerMargin` (0.25 of
  a cell) from ground they cannot stand on (unwalkable, unexplored, or off the map): a blocked step
  is tried along x alone, then along z alone, so they slide along a building's side or the fog's
  edge, and a step that would cross the margin is not taken (they stop within a step of it). A
  player already nearer than the margin may move within their cell's walkable ground. Steering
  ends a walk to a point; letting go stops at once. There is no pathing: the player steers round a
  building. While scouting the same stick flies the ship at its speed, anywhere on the map. L3
  walks to the ground under the pointer, as a right click does.
- **Held, a trigger turns the right stick to the view** while the player stands still: LT zooms (up
  is in; a full push crosses the 16 to 40 range in 1.5 seconds, times the Zoom speed and Invert
  zoom settings) and RT pans (in the stick's direction on the ground, at up to 30 units a second,
  detaching the view as a drag does; R3 brings it back). The trigger held first keeps the stick
  until it is let go. Nothing pans at a screen edge.
- Holding `E` (X on a controller) sets `PlayerIntent.Harvest`, which drives hand-harvesting a field, or collecting from
  or loading a building when one is the interaction target (see resources.md).
- Dragging the map with the right mouse button, or the left with Ctrl held, pans the camera
  without moving the character (a click with either walks, above); Space brings it back (see the
  camera below). A Ctrl + left press
  never selects, clicks, or places.

### Character and camera (presentation)

- `PlayerView` renders the player from the character scene
  (`src/Telaelus/assets/models/character/character.tscn`, the generated low-poly colonist; see
  art-style.md): it loads the scene, finds its `AnimationPlayer`,
  and plays an idle or walk clip based on whether the player is moving (clips are matched by their
  leaf name containing "idle" or "walk"/"run"), walking while the sim's `Player.Heading` is not
  zero. It faces the movement direction by rotating its own
  wrapper node, which preserves the character scene's baked orientation and scale. If the scene is
  absent it falls back to a capsule. All model-specific wiring lives in the scene, so swapping the
  character is an asset change, not a code change.
- `CameraRig` is an orthographic camera holding the fixed 2.5D angle (looking at its target from
  the direction of `(14, 16, 14)`). It sits the offset's length plus the visible world height away
  from the target (`ViewDistance`): an orthographic view looks the same from any distance, but at a
  fixed distance the lower edge of a tall view would dip below the ground and clip it. The
  directional light's shadow range follows (`ViewDistance` plus the visible height), since shadows
  are drawn only up to a set distance from the camera. It smoothly follows the player and zooms with the mouse wheel. The zoom is the world
  units visible across 720 pixels of window height (default 28, clamped between 16 and 40); each
  frame the camera's orthographic size is the zoom scaled by the viewport's height, so pixels per
  world unit depend only on the zoom and resizing or maximizing the window shows more or less of
  the map at the same scale. Orientation is set once and never changed, so the angle stays locked
  while it pans.

- **Free camera.** The camera looks at a ground point (`GroundCenter`). While **attached** that
  point glides after the player. A drag over the world (right button, or left with Ctrl; a press
  over a panel, a modal, or the top bar never starts one) **detaches** it once the pointer has
  moved more than 4 pixels (less is a click, which walks): the ground point grabbed at the press stays under
  the pointer at any zoom, the character does not move, and the view's center is kept inside the
  explored area's bounding box (`Simulation.ExploredBounds`: the whole map on a bounded map
  without fog), so panning never shows ground beyond the fog's edge. The drag's motion and release
  are followed before the UI, so it keeps going over a panel. A detached camera stays put.
- **The minimap** (presentation.md) moves the camera too: a left press on it centers the view on
  the ground point under the pointer (`CenterOn`), detached and kept inside the explored bounds as
  a drag is, and holding the button keeps it following the pointer. The player does not move.
- **The destination ring** (`WalkMarker`): a thin accent ring on the ground at the walk's
  `Destination` while the player walks, fading out over 0.3 s once they stop.
- **Coming back.** Space brings a detached camera back (a click to walk leaves it where it is: the
  player is looking at where they clicked): if the character is on screen (inside the view and not under an
  open panel), it slides back over 0.25 s with an ease-out and then follows; if not, it jumps
  straight to them. Harvesting, building, and opening dialogs leave it where it is. Hover, clicks,
  the panels, and placement all work wherever the camera looks; harvesting still needs the
  character beside a field.

## Related

- simulation.md (intent and commands, the loop), terrain.md (walkability), buildings.md (paths),
  resources.md (harvest), presentation.md.
