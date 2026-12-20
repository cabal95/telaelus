# A generated system

- Status: Implemented
- Id: 2612201018-generated-system
- Depends-on: 2612200920-away-time

## Summary

The home system grows from one planet and one asteroid field into a generated solar system: a
star, one to six planets of five kinds (three of them landable), and asteroid fields between
them, all from the world's seed. A cruise drive (C) crosses it in minutes. Cruise flies straight along the heading the ship
had when it engaged, with no steering, until the player turns it off or the ship nears a point of
interest (a planet, a field, or the star), where it drops out. Aiming at a marker when engaging
locks that marker, and the drive arrives at it.

Only the home planet can be landed on. Landing on the others, the cargo hold, and the outpost kit
come in the next changeset, "Outposts".

This is the first half of Part B, Milestone 3 in `docs/game-plan.md`. It settles what the
generator places and how the cruise drive works; "Outposts" settles how landing on a new planet
works.

## Motivation

- Milestone 3's goal is a second planet to settle. Before landing there means anything, the
  player has to be able to reach it, and the system has to have somewhere worth reaching.
- The flight model tops out at 500 m/s (and Box3D at 2,000 m/s). Planets millions of kilometers
  apart need a second way to move, one that leaves the physics.
- Splitting the milestone keeps each change playable and reviewable: this one ends with the whole
  system flyable; the next one ends with an outpost on another world.

## Design

### Scope

In:
- the system generator: the star, the planets (kind, landable or not, size, place), the asteroid
  fields
- points of interest and their markers on the HUD
- the cruise drive: engaging, speed, locking a marker, dropping out
- drawing far bodies
- saves and tests

Out:
- landing anywhere but the home planet, the cargo hold, the outpost kit, several planet sims in
  one session (all "Outposts")
- what a planet's kind means on the ground (its biome mix, deposits, colors in the planet view):
  here a kind is a name and a color seen from space; "Outposts" gives it a world
- orbital motion: planets and fields stay where they are generated
- fuel spent by the cruise drive (Milestone 5)

### The system generator

`SystemGenerator` makes the system from the world's seed. The home planet, the launch point, the
home asteroid field, and its rocks stay exactly as today (same places, drawn from the same
`System.Random(seed)`), so saves made in space since First flight still load with their rocks in
place. Everything new is drawn from a second generator (`System.Random(seed)` mixed with a
constant), after the home bodies.

- **The star** at the origin, as today. One kind of star for now.
- **The home planet** stays where it is (1e8 m from the star along +X, radius 200 km) and is
  always the Temperate kind. It is named "Home".
- **A system has 1 to 6 planets.** Any of them may be unlandable, and a system with no landable
  planet is valid. The starter system is the one exception: it always has Home, as its innermost
  planet, plus 0 to 5 rolled planets (1 to 6 in all), which may be of any kind.
- **Each rolled planet:**
  - **Orbit radius:** spread between 1e9 m and 3e10 m from the star, evenly in the logarithm with
    jitter within the middle 60% of each slot, so they stay in order and each is at least 25%
    farther out than the one before (with 5 rolled planets in the range).
  - **Place:** a random angle around the star in its plane (XZ), tilted out of it by up to 5°.
  - **Kind** (`PlanetKind`), with its size and color seen from space:

    | Kind | Landable | Radius | Color |
    |---|---|---|---|
    | Temperate | yes | 120 to 300 km | green and blue |
    | Barren | yes | 120 to 300 km | grey-brown |
    | Ice | yes | 120 to 300 km | pale blue-white |
    | Gas giant | no | 800 to 2,000 km | banded tan or teal |
    | Molten | no | 100 to 250 km | dark with glowing orange |

    Rolled with equal odds. "Landable" means the next changeset, "Outposts", can land there; in
    this one only Home can be landed on. An unlandable planet never has a landing zone.
  - **Name:** a Roman numeral by orbit order counting Home ("II", "III", ...), shown with its kind
    ("III, Ice").
- **Asteroid fields:** the home field (unchanged), plus 1 to 3 more, each at a random orbit radius
  in the planets' range and a random angle, clear of every planet's arrival sphere. Each is like the home field: 300 rocks, 4 to 80 m
  across, in a 6 x 2 x 2 km box, the small ones dynamic. They are named by letter (the home field
  "Field A"). Every field's rocks are in the physics all the time: measured during
  implementation, 1,200 rocks (about 730 dynamic) cost 0.2 to 0.6 ms a tick, so creating them
  only near the ship was not needed. Field A sits inside Home's arrival sphere, as it always has;
  every other pair of arrival spheres is apart.

### Points of interest

Every planet, every field, and the star is a point of interest (`PointOfInterest`: a name, a kind,
a center, and an arrival radius).

- **Arrival radius:** a planet's is its radius plus 30 km (an altitude of 30 km: above the landing
  zone's 10 km, a minute's flight from it at full throttle). A field's is 25 km from its center.
  The star's is 1e7 m (5e7 at first; Home is only 1e8 m from the star, so a sphere that big held
  the speed down on most trips from Home).
- **Markers** (HUD): each point of interest shows a marker where it is on screen, with its name and
  distance; one behind the ship or off screen shows at the screen's edge, pointing the way.
  Distances read in meters below 10 km, then km (with separators) below a million km, then
  "1.4M km". The locked marker (below) is highlighted, and so, before engaging, is the one the
  drive would lock now ("C: Cruise to II"). Markers show in both views. Off-screen markers pin
  to the edge above a band kept clear over the readouts, and no two labels overlap.
- **Altitude** on the HUD is measured from the nearest planet, and names it when it is not Home.

### The cruise drive

- **C** engages it (J is kept for a jump drive later). It charges for 3 s ("Cruise: charging"),
  during which the ship flies as usual; C again cancels. It will not engage in the landing zone or inside a field's arrival radius
  ("Too close to Field A").
- **The heading is fixed.** When the charge ends, the ship's nose is the cruise heading. The
  player cannot turn, strafe, or change the throttle while cruising (the inputs are ignored; the
  mouse look in the outside view still works). The ship leaves the physics while cruising: the sim
  moves it each tick itself, and it collides with nothing.
- **Locking:** if, when the charge ends, the nose is within 3° of a marker, the drive locks that
  point of interest and holds the heading on it for the whole trip, turning the ship with it.
  Aiming by eye is that precise; a 1e10 m trip aimed only by hand would miss a planet by
  thousands of km. With nothing within 3°, the heading never changes.
- **Speed:** each tick, the distance to the nearest arrival sphere (any point of interest, along
  any direction; spheres the ship is still inside do not count) divided by 4 s, at least
  2,000 m/s and at most 3e9 m/s. So the ship speeds up as it leaves everything behind, and slows
  as it nears anything, without the player doing anything. (It was 8 s in the draft; trips took 4
  to 6 minutes, so it was halved.) Measured trips from Home take 2.2 to 2.9 minutes; a test keeps
  every clear trip under 5.
- **Never through a planet.** Inside a planet's arrival sphere, a heading into the planet stops
  the drive 1 km above its surface.
- **Dropping out:**
  - C again, any time.
  - Entering any point of interest's arrival sphere (from outside it). A locked target drops the
    ship at its own arrival sphere, facing it; passing through another one on the way also drops
    out (the ship would otherwise cross a planet or a field at speed).
  - On dropping out the ship returns to the physics at the throttle's speed along its nose, with no
    spin, and flies as usual.
- **Down moves from C to Ctrl.** Strafing up and down becomes Space and Ctrl (the HUD's
  controls line changes with it).
- **The HUD** shows "C: Cruise" when it can engage, the charge, and while cruising the speed and
  the lock ("Cruise 1.2M km/s to III").

### Drawing the system

- `SpaceView` draws every planet, not only Home. A body beyond the far plane (1e6 m) is drawn at
  the sky distance (800 km) along its direction, scaled so it covers the same angle, behind
  nearer bodies, the way the star is drawn today. A planet that small shows as at least a few
  pixels, so its marker always has something under it.
- Fields far away are not drawn (their marker stands for them); their rocks are drawn as today
  when within the far plane.

### Saves

- `SpaceSaveData` gains the cruise state: charging (with the time left), cruising (heading and
  locked point of interest by index), or off. The system itself is regenerated from the seed as
  today; the extra fields' dynamic rocks are saved by field and index.
- `SaveFormat.Version` stays 3: the section only gains fields, and older space saves load with
  cruise off and their home rocks where they were.

### What cruise looks like

The real view stays: the system, its planets, and the markers are drawn as in normal flight, so
the locked target grows from a dot to a disc as the ship nears it. On top of it, driven by the
cruise speed (0 at 2,000 m/s, full at 1e8 m/s and above):

- **Speed streaks.** The dust near the ship (`SpaceView`'s dust layer) stretches into streaks
  along the heading, longer and brighter with speed, and rushes past the cockpit.
- **A blue shift ahead.** The backdrop stars within about 40° of the heading tint toward blue,
  and those behind toward red, by up to a light tint at full speed. The stars do not move.
- **The charge (3 s):** the ship shakes slightly, more toward the end, and the reticle shows the
  charge.
- **Engaging:** a short white flash (0.2 s) and the streaks snap to their length.
- **Dropping out:** a short flash, and the streaks shrink back to dust over 0.5 s.

It is drawing only: the sim knows nothing of it. Sound waits until the game has audio. Tunnels
and a wormhole are kept for the jump drive (J), so the two drives look different.

## Code changes

- `Telaelus.Sim/Space/SystemGenerator.cs`: planets, kinds, fields, points of interest, keeping the
  home bodies and their random draws as they are.
- `Telaelus.Sim/Space/PlanetBody.cs` (new): a planet's name, kind, center, radius, and whether it can be landed on.
  `PlanetKind` (new): Temperate, Barren, Ice, Gas giant, Molten, with whether each is landable.
- `Telaelus.Sim/Space/PointOfInterest.cs` (new).
- `Telaelus.Sim/Space/CruiseDrive.cs` (new): its state, engaging, the speed rule, locking,
  dropping out; `StarSystem.Step` moves a cruising ship instead of stepping it in the physics.
- `Telaelus.Sim/Space/StarSystem.cs`: several planets and fields; altitude and the landing zone
  from the nearest planet (landing still only at Home); `ShipIntent` gains `Cruise` (a press).
- `Telaelus.Sim/Space/SpaceSaveData`: the cruise state, rocks by field.
- `Telaelus/Presentation/Space/SpaceView.cs`: every planet, far bodies at the sky distance; the
  cruise look (streaks, the blue shift, the charge shake, the flashes).
- `Telaelus/Presentation/Space/FlightHud.cs`: markers, cruise lines, C and Ctrl in the controls
  line.
- `Telaelus/Presentation/GameRoot.cs`: C for cruise in `FlightInput`, Ctrl for down in
  `ReadShipIntent`.
- `Telaelus/Testing/`: `aimShip { at }` (debug: turns the ship's nose to a point of interest by
  name), snapshot fields, schema.

## Blueprint updates

- `space.md`: "The home system" becomes "The system" (the generator, kinds, points of interest);
  a new "The cruise drive" section; the HUD and the space view; saves.
- `testing.md`: the new tests, `aimShip`, the snapshot fields, the `cruise` scenario.
- `game-plan.md`: Milestone 3's first half done; its open question on the generator and the
  cruise drive settled (landing stays open for "Outposts").

## Playtest fixes

Found playing it, fixed before it was pushed:

- **F3 showed nothing in space.** `GameRoot` returned from the space frame before refreshing the
  debug overlay. It now refreshes there too, with a system line in place of the world line
  (seed, planet and field counts, the nearest planet and the height over it, the cruise drive),
  so a bad system's seed can be read off.
- **The target vanished on approach,** then came back small. A far planet is drawn at 720 km,
  scaled to cover the same angle, and it was sized by the tangent of that angle: past 45° the
  drawn sphere was larger than its distance and held the camera inside it. It is now scaled by
  the same factor as its distance, which can never reach the camera.
- **Arriving stared at the planet's middle.** Nearing a locked planet, once it covers 12° of
  angular radius, the nose now pitches up off the heading, easing to the planet's limb at the
  arrival sphere, so the horizon crosses the middle of the view and the planet fills the lower
  half when the drive cuts out.

## Verification

- Unit tests (`Telaelus.Sim.Tests`):
  - the same seed makes the same system; Home, the launch point, and Field A's rocks are unchanged
    from today for a set of seeds
  - over many seeds, the rolled planets are 0 to 5 (the starter system's Home makes 1 to 6), every
    kind appears, some systems have no landable rolled planet, orbits sit apart as specified,
    there are 2 to 4 fields in all, and no arrival spheres overlap
  - only Home has a landing zone
  - cruise: will not engage in the landing zone or a field; charges for 3 s; ignores turns and
    throttle; speed follows the rule; locks a target within 3° and not one at 4°
  - a locked trip from the launch point to each planet drops out at its arrival sphere, facing it,
    in under 5 minutes of game time; an unlocked heading at nothing flies on until C
  - a path crossing another arrival sphere drops out there
  - dropping out returns the ship to the physics at the throttle's speed
  - a save mid-cruise loads mid-cruise and finishes the same trip
- Integration scenario `cruise.json`: start in space; `aimShip` at a planet; C; the charge; cruise
  with the lock showing; `advanceSpaceTime` 300 s; dropped out at the planet's arrival sphere
  with its marker ahead. Screenshots of the markers, the charge, cruising at low and high speed,
  and the arrival.
- The other scenarios and the bot compare against the Away time batch are unchanged (bots never
  leave the planet).
- Played: fly from Home to each planet and a field, by locking and by hand.
