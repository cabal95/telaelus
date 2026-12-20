# Cargo

- Status: Proposed
- Depends-on: 2612201531-station

> On hold: the Station changeset (completed/2612201531-station.md) is implemented. Playtest
> review: cargo launches go only to the station, so the launcher and orbit caches here are
> replaced by the station's. This draft will be rewritten as the milestone's second changeset, the
> hold and upgrades: its hold and hold weights carry over, loading at the station as well as on
> planets.

## Summary

The first half of Part B, Milestone 4. The Scout gets a **cargo hold** (100 Cargo), loaded from and
unloaded into a planet's storage while the ship stands on that planet, so the player can carry
goods between planets. A new tier 4 building, the **Cargo Launcher**, sends a payload of up to 50
Cargo to orbit with no ship flying it, paid for in Rocket Fuel and Liquid Oxygen, once or on
repeat. Launched cargo gathers in the planet's **orbit cache** beside its launch point, where the
ship collects it into the hold (or drops its hold off). The station (the milestone's second
changeset) is later built at a cache from launched parts.

## Motivation

Outposts start with 50 Wood, 50 Stone, and 35 Iron and nothing researched; today nothing else can
reach them, and nothing a planet makes can leave it except as the ship itself. The game plan's
Part B rests on planets supplying space (fuel, parts, hulls); that needs a way to move goods off a
planet and between planets. The Outposts changeset moved the hold here, and the milestone names
cargo launches as the semi-automated way off a planet.

## Design

### Hold weights (one measure for everything)

- Every unit of a resource takes up **hold weight**, measured in Cargo: a Cargo resource its
  existing Cargo weight (resources.md: Circuit 0.25, Iron 1, Hull Plate 2, Engine 25, and so on); a
  Bulk, Fluid, or Secure resource 0.5 a unit. Water cannot be carried (it is capacity, not stock).
  `ResourceDefs.HoldWeight(type)` gives it; the Cargo Launcher's payload uses the same weights.
- So the outpost kit's stock (50 Wood, 50 Stone, 35 Iron) weighs 85 Cargo, and an Engine 25.

### The hold

- `ShipDef.HoldCapacity`: the Scout's is 100 Cargo. The hold (`CargoHold`, in `Telaelus.Sim.Space`,
  keyed by `ResourceType` from the shared `Resources` namespace, so the seam holds) is a set of
  amounts with `Used`, `Free`, `RoomFor(type)`, `Add`, and `Take`. It belongs to the ship and goes
  wherever it goes: into space, onto a pad, through a relaunch. The session keeps it while the ship
  stands on a planet.
- **Loading and unloading on a planet** (`Session.LoadHold(type, amount)`, `UnloadHold(type,
  amount)`): while the ship stands on the planet the player is on (on a pad, at a Shipyard, or
  beside the HQ). Loading takes from storage only what is there and what fits in the hold.
  Unloading adds only what storage has room for (`RoomFor`, resources.md) and leaves the rest in
  the hold, so the hold is never a way past a storage limit.
- **The Hold section** in the panel of the building the ship stands at (its Landing Pad or
  Shipyard; the HQ's panel when it stands beside the HQ): the hold's fill ("Hold 40 / 100"), then a
  row per resource that is in the hold or in storage, discovered, and carriable: its amount in
  storage and in the hold, and buttons to load or unload 10 or all. An "Unload all" button empties
  what fits.
- **In space** the cockpit HUD shows the hold's fill under the speed ("Hold 40 / 100").

### The Cargo Launcher

- A new building: tier 4 (after the Shipyard in the Assembly tier list), 6 x 6, cost 20 Steel Beam,
  10 Hull Plate, and 5 Circuit, 25 Power, no Water (placeholders for tuning). Not a network
  storage building. Its model: a short launch rail on a pad with a payload pod on it, a fuel tank,
  and a control booth; a blue accent.
- **A payload** is up to 50 Cargo of hold weight (`PayloadCapacity`). Each launch costs **100
  Rocket Fuel and 40 Liquid Oxygen** (`CargoLaunchCost`), a fifth of the ship's fuel, whatever the
  payload weighs.
- **The manifest.** The player sets a manifest in the launcher's panel: up to four lines of a
  resource and an amount, adding up to at most 50 Cargo. While switched on and online, the launcher
  loads its manifest from storage into its pad (a buffer of its own, filled a line at a time as
  storage holds it; a manifest change returns what it held that the new one does not want, as a
  return in full).
- **Launching.** The Launch button launches once the pad holds the whole manifest and storage
  holds the fuel. **Repeat** (a toggle, off by default) launches by itself every time both are true,
  which is the semi-automated part: a planet with a full Rocket Fuel line can ship 50 Cargo of
  Steel Beams every time they pile up. A launch takes 3 s on the pad (the pod lifts off, a short
  plume), then the cargo is in orbit.
- **Planets pause while away**, so a launcher launches only while the player is on that planet, or
  during that planet's catch-up on landing (its launches then land in the cache at once, before the
  ship puts down). Nothing launches while the player flies.
- The sim raises `CargoLaunched(payload)` on the planet; the session moves the payload into that
  planet's orbit cache, during a catch-up too (the session already collects the planet's events).
- Bots do not build it; the `launch` goal and the bill of materials are unchanged.

### Orbit caches

- Each planet the player has a base on can have an **orbit cache**: launched cargo floating beside
  its launch point (2 km ahead of it, so the ship launching there is not inside it). It has no
  limit. It exists while it holds anything; then it shows as a point of interest with a marker,
  "Home cargo" (or "III cargo"), and is drawn as a small cluster of pods with blinking lights.
- **Collecting:** within 500 m of a cache, the HUD shows "F: Collect from Home cargo"; F moves into
  the hold as much as fits, a resource at a time in the cache's order (the order it arrived in).
  What does not fit stays.
- **Dropping off:** within 500 m of a cache, or of where a planet's cache would be, Shift+F moves the
  whole hold into it. This lets the player leave cargo in orbit for later (and, with the station,
  build there). A hold dropped at a planet's cache does not reach that planet's storage; landing
  and unloading does.
- **Not here:** there is no way to send cargo down from orbit without landing (the station's
  changeset may add one), and caches do not move, decay, or get stolen.

### The outpost kit

Unchanged: it stays free and automatic on the first landing. Making it cargo (researched, built,
carried in the hold, 85 Cargo) is a changeset of its own after this one (open question 3).

### Saving

- The session save holds the hold's contents and each planet's orbit cache (resource and amount,
  in order). The planet save holds each Cargo Launcher's manifest, repeat setting, and what its pad
  holds. Older saves load with an empty hold and no caches.

## Code changes

- `Telaelus.Sim.Resources`: `ResourceDefs.HoldWeight`.
- `Telaelus.Sim.Space`: `CargoHold`; `ShipDef.HoldCapacity`; `OrbitCache` per planet index in
  `StarSystem`, as a point of interest; `Collect` and `DropOff` on the system; the HUD's prompts.
- `Telaelus.Sim.Planets`: the Cargo Launcher (`BuildingType`, def, manifest and pad buffer,
  `CargoLaunched` event, repeat); research tier list.
- `Telaelus.Sim.Sessions`: the hold across contexts, `LoadHold`, `UnloadHold`, launches into
  caches (also during catch-up), save data.
- Presentation: the Hold section, the launcher's panel (manifest, Launch, Repeat), the launch
  animation, the cache's model and marker, the HUD line and prompts, F and Shift+F in space.
- Asset factory: the Cargo Launcher model and preview, the cargo pod model.

## Blueprint updates

- space.md: the hold, orbit caches, collecting and dropping off, the HUD.
- buildings.md: the Cargo Launcher (table, tier list, panel text, model).
- resources.md: hold weight.
- presentation.md: the Hold section, the launcher's panel, the HUD.
- saving.md: the hold, the caches, the launcher's state.
- testing.md: the new tests and scenario.
- game-plan.md: Milestone 4's first changeset done; what it settled.

## Open questions

1. **Hold size and weights.** The Scout's hold at 100 Cargo, and raw and fluid resources at 0.5
   Cargo a unit. 100 carries the kit's stock with room to spare, or 4 Hull Sections, or 200 Rocket
   Fuel. Bigger holds come with upgrades at the station.
2. **Where launched cargo goes.** An orbit cache over the launching planet (recommended: simple,
   visible, and the station's later home), or straight into another planet's storage (no flying
   needed, but it skips the space game the cargo is meant to feed).
3. **The outpost kit as cargo:** later, in its own changeset (recommended, to keep this one to the
   hold and launches), or here.
4. **The launcher's numbers:** tier 4, 50 Cargo a launch, 100 Rocket Fuel and 40 Liquid Oxygen a
   launch. Tier 3 would open it before the Shipyard, but Rocket Fuel comes from tier 2's Fuel Plant
   either way.
5. **Dropping cargo in orbit (Shift+F):** in this changeset (recommended; it makes caches useful as
   a staging area before the station exists), or only collecting.

## Verification

- Sim tests: hold weights for every resource; the hold's room and limits; loading takes only what
  storage has and the hold fits; unloading leaves what storage cannot take; the hold survives
  launch, landing, relaunch, and save and load; a launcher loads its manifest, launches only with
  the pad full and the fuel in storage, takes the fuel, and repeats; a manifest change returns what
  is no longer wanted; launches during a catch-up reach the cache; collecting fills the hold in
  order and leaves the rest; dropping off moves the whole hold; old saves load empty.
- A scenario: build a Cargo Launcher on Home (seeded stock), set a manifest, launch, fly to the
  cache, collect, fly to III, land, unload, and see the stock arrive; screenshots of the panel, the
  launch, the cache, and the HUD.
- The integration tests, the bot tests (no change to their runs), and the headless check.
