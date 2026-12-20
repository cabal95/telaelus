# Part B roadmap: the milestones after First flight

- Status: Implemented
- Id: 2612192048-part-b-roadmap
- Depends-on: 2612191952-first-flight

## Summary

The game plan says Part B's later milestones "are planned once First flight is playable". It is
playable now, so this changeset plans them. It orders Part B into five milestones after First
flight. Each ends in something playable and proves one new piece of the architecture:

1. **Away time:** planets catch up when you land.
2. **A generated system:** a procedural generator makes each solar system (its planets and what
   else is in space); the player cruises to another planet and starts it from an outpost kit.
3. **The station and cargo launches:** planets launch cargo to a station in orbit without the
   ship flying it; the ship docks there and is upgraded.
4. **Fuel and hull:** the ship burns fuel and takes damage, and a lost ship has a rule.
5. **Hostiles:** AI ships, weapons, and ammunition.

Then **other systems and jumps**, and **new ship types** (fighters, frigates, haulers, miners).

No code changes: this changeset edits `docs/game-plan.md` only. Each milestone gets its own
changeset (or several) when its turn comes, and that is where its details and its open questions
are settled.

## Motivation

- First flight proved the session, the handoff, and saves, but the flight has no stakes yet:
  fuel is spent only at launch, nothing can hurt the ship, and the factory's output stops mattering
  once the ship is up.
- The direction (phase-2-direction) fixed what Part B holds but not the order. The order matters:
  most later pieces need an earlier one, so an order chosen now keeps each milestone small.
- The open questions need a home. Placing each on the milestone that settles it says when it must
  be decided, without deciding it before the work that informs it exists.

## Design

### The order, and why

Each milestone builds only on the ones before it:

- **Away time first.** Every milestone after it sends the player away from the home planet for
  longer, and today the planet stands fully still while they fly. Catch-up is already decided in
  outline (phase-2-direction), is planet-side and small, and several planets need it. It also
  proves stepping a planet off the game clock, behind a loading screen.
- **A generated system right after.** It brings several pieces the later milestones need: a
  system worth flying around (planets of different kinds, asteroid fields and other objects),
  travel between planets fast enough to play (a cruise drive), a cargo hold (the outpost kit is
  carried), and several planet sims in one session, each paused and caught up on its own.
- **The station next.** Parts launched to orbit is the decided handoff for everything after the
  first ship. A station is needed to fit upgrades and, later, to build ships. It also brings
  docking, which the outside view was kept for. Cargo launches move goods without the player
  flying every load, which several planets make necessary.
- **Fuel and hull after the station.** They give flight its stakes and the factory a reason to
  keep running (fuel to refill, hull plates to repair), and by then there are several places to
  refuel and repair and real distances to plan fuel for. Hazards come before hostiles, as decided,
  and damage from asteroids is the first hazard. Losing a ship has to be settled here, since
  hazards can destroy one.
- **Hostiles after that,** so combat has something to defend (a station, several planets) and
  ammunition has a factory to come from.
- **Other systems and ship types last.** Jumps need a galaxy map and more system sims; new ship
  types need the station's building and the roles combat and mining give them.

### Part B, Milestone 2: Away time

- **Catch-up on landing.** A planet steps for the time the player was away, up to a cap, on a
  background task while a loading screen shows. Decided in phase-2-direction; this sets the cap.
- **A summary on landing:** what happened while away (resources made, blackouts, research done),
  as a panel the player closes. The notifications that would have shown are merged into it.
- **The start choice stays** on New Game, so work on the ship (asteroids, travel, combat) never
  has to start from nothing on the planet. If that work needs a base to land on or launch from,
  starting in space can use a fixed seed with a base generated on the starter planet.
- Proves: the session's clock, a planet stepped off the game clock, the loading screen on landing.
- Settled in its changeset: the catch-up cap (a starting point: 3 game days, 30 minutes of sim
  time, measured when built), and what the summary holds.

### Part B, Milestone 3: A generated system

- **A system generator.** A procedural generator makes a solar system from a seed, as the world
  generator makes a planet: its star, how many planets and of what kinds (from the planet
  definitions), where they sit, and the objects in space between them (asteroid fields and the
  like). The home system is generated with the starter planet as its home planet.
- **Planets of other kinds.** The other planets are generated worlds of their own kinds, each its
  own planet sim with its own seed, biomes, and deposits.
- **A cruise drive.** At 500 m/s a flight between planets would take hours, so the ship gets a
  travel mode: engaged clear of any body, it carries the ship far faster than flight, slowing as
  a body nears and dropping back to normal flight near it. A trip between planets takes a few
  minutes. A starting point: in cruise the ship leaves the physics world and moves on its own (no
  collisions at cruise speed), and rejoins it on the drop.
- **A cargo hold.** The ship carries cargo, loaded from storage when it launches. The first cargo
  is the outpost kit.
- **Landing on a new planet, without flying down.** The ship never flies into a planet's
  atmosphere. Landing from a planet's landing zone (as today) puts the player on the surface, in
  one of two ways that its changeset chooses between:
  - the player alone, walking, with the ship left in orbit; or
  - the ship hovering about one cell above the surface.

  Either way, on a planet with no base the only building that can be placed is the outpost kit.
- **The outpost kit** lands as a small start that extracts and launches (an Outpost-like base with
  a pad), not a full HQ.
- **Several planets in one session.** Only the one the player is on steps, and each catches up on
  its own when visited (Milestone 2). Saves hold several planets.
- Proves: a generated system, the session owning several planets, each paused and caught up apart,
  and travel across a system.
- Settled in its changeset: what the generator places (how many planets, their kinds and
  spacing, which objects), how fast the cruise drive is and how near a body it drops out, and
  which way landing works.

### Part B, Milestone 4: The station and cargo launches

- **Cargo launches.** A planet's launch facility sends a payload (parts and fuel) to orbit with no
  ship flying it: semi-automated, paid for in fuel. At first it goes to the station; later,
  perhaps, between planets.
- **The station** is built in orbit around the home planet from launched parts (a hub first,
  modules after). It holds cargo.
- **Docking.** The ship docks at the station in the outside view (a docking zone and an assisted
  final approach).
- **Upgrades.** At the station the ship fits upgrades from parts: more thrust and more cargo
  space. A bigger tank and more hull follow in Milestone 5; the optional Laser Lens and Shield
  Emitter wait for Milestone 6.
- **The ship also carries cargo** between the planets and the station in its hold (Milestone 3).
- Proves: bodies built from parts in a system sim, docking, and cargo moving between contexts
  without the player.
- Settled in its changeset: what a cargo launch costs and carries, and what the station is made of.

### Part B, Milestone 5: Fuel and hull

- **Fuel.** The ship has a tank, filled from storage at launch and on landing (Rocket Fuel and
  Liquid Oxygen), or from the station's cargo when docked. Thrust burns it in proportion to the
  thrust used, and the cruise drive burns it too.
- **An empty tank never strands the ship.** It flies at 10% of its top speed, with no cruise
  drive, so the player can always limp somewhere to refuel.
- **Hull.** The ship has hull points. A collision costs hull by its impact speed; a gentle bump
  costs nothing. Landing or docking repairs the ship from Hull Plates in storage or the station's
  cargo.
- **The first hazards:** the asteroid field, with some rocks fast-moving, so the field is a place
  to fly carefully.
- **The HUD** shows fuel and hull.
- **Losing a ship** is settled here. The leading idea for the Scout: it is not lost. Its cargo is
  dropped, and the ship returns to the nearest place that can take it (a planet with an open
  shipyard, spaceport, or launch facility, or the station) with 10% of its hull. Other ship types
  get their own rule when they are added.
- Proves: the space sim changing a planet's or the station's stock through the session, and a
  ship's state that matters across trips.
- Settled in its changeset: losing a ship, how fuel burns (Rocket Fuel and Liquid Oxygen kept
  apart in the tank, or burned as a mix), and what damage costs.

### Part B, Milestone 6: Hostiles

- **AI ships** start with patrols only: they are neutral, and fight only once attacked. Hostiles
  that attack first come later.
- **Weapons and ammunition.** The ship fires a forward gun; ammunition is a part the factory makes
  and the ship carries. The Laser Lens and Shield Emitter become upgrades.
- **Combat damage** uses Milestone 5's hull and losing a ship.
- Proves: AI in the space sim, ray and shape casts for weapons, and combat's load on the physics.
- Settled in its changeset: where patrols fly, and how a patrol answers an attack.

### Later

- **Other systems and jumps:** a galaxy map, a jump drive (an upgrade), and more system sims from
  the system generator.
- **New ship types,** built at the station: fast fighters, frigates, combat ships, haulers, and
  miners that work asteroids.
- **Hostiles that attack first,** PvP, and boss fights (the last two likely but not committed).
- **Multiplayer,** after phase 2.

## Code changes

None.

## Blueprint updates

No blueprint changes; nothing about the running game changes. `docs/game-plan.md` changes:

- **"Scope Discipline":** after "Part B, Milestone 1: First flight (done)", a section per
  milestone above (2 to 6), each a few bullets: what it adds, what it proves, and what its
  changeset settles. "Later Part B milestones ... are planned once First flight is playable"
  becomes the "Later" list.
- **"Open Questions":** each Part B question names the milestone that settles it:
  - the catch-up cap and the summary: Milestone 2
  - the system generator's contents, the cruise drive's speed, and how landing works: Milestone 3
  - what happens when a ship is destroyed, and how fuel burns: Milestone 5
- **"Part B: In-Space":** "Systems and jumps" adds that systems are generated from a seed.

## Verification

- `docs/game-plan.md` reads consistently with the decisions in phase-2-direction and
  space-flight-decisions, and each milestone builds only on milestones before it.
- Each milestone is a playable slice: something the player does that they could not before.
