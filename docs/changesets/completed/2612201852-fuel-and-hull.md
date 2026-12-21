# Fuel and Hull

- Status: Implemented
- Id: 2612201852-fuel-and-hull
- Depends-on: 2612201819-home-unclaimed

## Summary

The Scout gets a fuel tank and hull points (Part B, Milestone 5). Thrust and the cruise drive burn
fuel; an empty tank leaves the ship at 10% of its top speed with no cruise drive, so it is never
stranded. Collisions cost hull by impact speed, which makes the asteroid fields the first hazard.
Landed at a base or docked at a station, the player refuels from Rocket Fuel and Liquid Oxygen and
repairs from Hull Plates, by hand from the ship's panel. A Scout whose hull reaches 0 is not lost: its
cargo is left floating at the wreck in a cargo pod to come back for, and the ship is towed to the
nearest place that can take it with 10% of its hull.

## Motivation

Space has had no costs since the launch: the ship flies anywhere for nothing and hits rocks for
nothing. A tank gives the factory's fuel a use after the launch and makes the distance between
bases matter; hull points make flying through a field a choice, and give Hull Plates a use in
space. Losing the ship is settled now so that combat (Milestone 6) can build on it.

## Design

### Fuel

- **One gauge.** The tank holds **Fuel**, a single number: 1 Fuel is 1 Rocket Fuel and 0.4 Liquid
  Oxygen, the 5 to 2 ratio every launch already uses. The player sees one bar, never two that run
  out at different times.
- **The Scout's tank** (`ShipDef.FuelCapacity`) holds 300 Fuel (300 Rocket Fuel and 120 Liquid
  Oxygen to fill from empty).
- **Burning** (placeholders, tuned in play):
  - **Thrust:** 1 Fuel for every 250 m/s of speed the main and side thrusters add or brake
    (from rest to the stock top speed, 2 Fuel). Turning is free.
  - **The cruise drive:** 0.15 Fuel a second while cruising, charging free. A trip from Home of 3.3
    to 4.4 minutes costs 30 to 40 Fuel stock; Thrusters shorten the trip, so they save fuel.
  - A full tank is about eight trips across the system, with the flying at each end.
- **An empty tank:** the throttle reaches only 10% of top speed (50 m/s stock), the side thrust
  and braking are cut to 10% as well, and the cruise drive will not charge ("No fuel to cruise").
  Running dry while cruising drops the ship out. The ship can always crawl to a station or a
  landing zone. Turning still works.
- **Launching:**
  - From a Shipyard (the full bill or a relaunch, both unchanged) the ship leaves with a full
    tank: the 500 Rocket Fuel and 200 Liquid Oxygen of the launch are the fuel to reach orbit,
    and the tank is filled with it.
  - From a Landing Pad the launch burns 10 Fuel from the tank. With less than 10 Fuel it cannot
    launch ("Needs 10 Fuel: refuel first" under the pad's button).
  - Leaving a planet being scouted burns nothing.
- **Refuelling is by hand.** Once aboard, it is just fuel: Rocket Fuel and Liquid Oxygen go in at
  5 to 2 and come out only as Fuel, never back into storage.
  - **Where:** the ship's section of a planet panel while the ship stands there (the Landing Pad's,
    or the Shipyard's it is parked beside), from that planet's storage; and the station panel while
    docked, from the station's storage. Never while scouting a planet with no base.
  - **Refuel** (`Session.CanRefuel`, `Refuel`) fills the tank as far as storage allows at 5 to 2,
    in whole Fuel, the oxygen rounded up to whole units. A dim note under the button names what
    it will take ("120 Fuel for 120 Rocket Fuel, 48 Liquid Oxygen"); the button is off with the
    tank full ("Tank full") or nothing to fill it with ("Needs Rocket Fuel and Liquid Oxygen").

### Hull

- **Hull points:** the Scout has 100 (`ShipDef.Hull`).
- **Damage from collisions.** The ship's shape reports Box3D contact hit events
  (`b3ContactHitEvent.approachSpeed`). A hit faster than 10 m/s costs `(speed - 10) x 0.04` hull
  times the other body's share: 1 for a static body (the station, rocks of 20 m and over), and
  the rock's mass over the rock's and ship's for a dynamic rock. Head-on into a large rock: 2 hull
  at 60 m/s, about 6 at 150 m/s, and about 20 at the stock top speed (500 m/s), so it takes five
  full-speed crashes to wreck the Scout. Bumping the station at docking speed costs nothing. Cruising and docking move the ship outside the physics, so they never hit. Planets cost
  nothing (the ship is held above them, not hit).
- **Repairing is by hand,** in the same places as refuelling: each press of **Repair**
  (`Session.CanRepair`, `Repair`) takes 1 Hull Plate from storage and restores up to 25 hull (a
  full repair of the Scout is 4 plates). A dim note under the button names what the plate buys
  ("1 Hull Plate for 25 hull", or "for 8 hull" when less is missing), so a nearly whole hull is
  never mended at the cost of a plate unless the player chooses to; it is off at full hull ("Hull
  whole") or with no plates in storage ("Needs a Hull Plate").

### Losing the Scout

- **At 0 hull the Scout is wrecked, not lost:**
  - everything in the hold is left at the wreck in a cargo pod (below), and the hold is empty;
  - the ship is towed to the nearest place that can take it, by straight-line distance from the
    wreck: a station (it arrives docked) or a planet with a base and room for it (a free Landing
    Pad, or a Shipyard; it lands as usual, catching up). With none (a game started in space before
    any outpost), it is put at rest at the launch point over Home;
  - it arrives with 10 hull and at least 30 Fuel (its tank if fuller), ready to refuel and repair
    there by hand;
  - upgrades stay fitted.
- **The presentation:** the panels close and the view fades in at the new place. On a planet a
  lasting toast "Scout wrecked" says "Towed to Home. Its cargo floats where it was wrecked (Lost
  cargo)."; left in space (docked, or at Home's launch point) the flight HUD's message line says
  the same.
- Other ship types get their own rule when they are added.

### Cargo pods (`CargoPod`, `StarSystemPods.cs`)

- **What a pod is:** the hold's contents at the wreck, held still at the wreck's position. A pod
  has no physics body, so rocks never knock it away and the ship flies through it. Every wreck
  with cargo leaves its own pod (a wreck with an empty hold leaves none); pods never expire.
- **Finding it:** each pod is a point of interest named "Lost cargo" (numbered when there are
  several: "Lost cargo 2"), with a marker and distance on the HUD like a planet or a field. It
  has a small arrival sphere (2 km), so the cruise drive can lock it and drop out beside it.
- **Recovering it:** within 50 m of a pod (`RecoverRange`), slower than 20 m/s, with the cruise
  drive off, the HUD offers "L: Recover cargo" (L is already the context key for landing and
  docking). L moves the pod's contents into the hold in the pod's order, as far as the hold has
  room in whole units; what does not fit stays in the pod. An emptied pod is gone. The flight
  HUD's message line says what came aboard ("Recovered: Iron 10, Glass 10"), or "Hold full:
  nothing recovered" (the planet's toasts wait while in space).
- **Its look:** a small crate model with a glowing beacon on a mast (`ships/cargo_pod`, asset
  factory), drawn at the pod's position. Its HUD marker goes when it is recovered.
- **Saved** with the system: each pod's position and contents.

### The HUD and panels

- **The gauges, Fuel and Hull,** each with its number and a bar; fuel under 20% and hull under
  25% turn the bar to the warning color:
  - **in the cockpit** they are the console's left (Fuel) and right (Hull) screens, the bar over
    each screen's glowing band (`CockpitGauges`);
  - **in the outside view** they move to the `FlightHud`, two bars at the bottom left.
- An empty tank shows "No fuel: 10% thrust" under the reticle. A hit that costs hull gives the view
  a short shake scaled to the damage.
- **The Hold section** of a planet panel (the Shipyard's or the Landing Pad's) and of the station
  panel shows Fuel and Hull, each with its button (Refuel, Repair), above the hold's fill
  (`buildingDetail/hold/refuel`, `buildingDetail/hold/repair`, `station/hold/refuel`,
  `station/hold/repair`).

### Saves and the rest

- The session saves the tank and the hull (`SessionSaveData`); an older save loads full.
- New Game "In space" starts full.
- **Bots** stop at the first launch, so nothing changes in their runs or the bill of materials.

## Code changes

- `Telaelus.Sim.Space`:
  - `ShipDef`: `FuelCapacity`, `Hull`, and the burn numbers (`ThrustFuelPerMeterPerSecond`,
    `CruiseFuelPerSecond`, `EmptyThrust`).
  - `Ship`: `Fuel` and `Hull`; the flight model caps the throttle and thrust when the tank is empty
    and burns by the speed change it applies; `CruiseDrive` burns while cruising and refuses to
    charge when empty.
  - `SpacePhysics`: hit events enabled on the ship's shape, read each step (`Hits`: the other
    body and the approach speed).
  - `StarSystem`: hull damage from hits, and `Wrecked` when the hull reaches 0.
- `Telaelus.Sim.Space`, cargo pods: `CargoPod` (position, contents), the system's pods as points
  of interest with an arrival sphere, `RecoverablePod`, and `TryRecover` into the hold.
- `Telaelus.Sim.Sessions`: refuelling and repairing by hand where the ship stands or is docked
  (`CanRefuel`, `Refuel`, `CanRepair`, `Repair`, taking from a planet's stock or a station's
  storage), the pad launch's 10 Fuel, the Shipyard
  launch filling the tank, the wreck's tow (`TowWreck`: picks the place, empties the hold, lands or
  docks), and the save fields.
- `Telaelus.Sim.Planets`: none beyond taking from storage through the session.
- Presentation: `FlightHud`'s bars and warnings, the hit shake, the ship section's lines, the
  toasts, the wreck's fade, the pod's model, marker, and "L: Recover cargo".
- Assets: the cargo pod model (`ship_gen.py`) with its kept preview.
- Scenario commands: `setShip` `{ fuel?, hull?, wreck? }` (debug), and snapshot fields
  `space.fuel`, `space.hull`, `space.gauges`, `space.pods`, `space.recoverable`, and the Fuel and
  Hull rows (`ui.shipService`, `space.stationPanel.service`).

## Blueprint updates

- `space.md`: the ship's numbers, burning, the empty tank, launching, refuelling, hull damage,
  repair, the wreck, the HUD, saves; the line "No fuel, health, or damage in flight" goes.
- `buildings.md`: the Landing Pad's launch costs 10 Fuel; a Shipyard launch fills the tank.
- `presentation.md`: the toasts.
- `saving.md`, `testing.md`, `game-plan.md` (Milestone 5 done; its settled questions).

## Verification

- Sim tests:
  - burning: thrust from rest to top speed costs 2 Fuel; a cruise burns 0.15 a second; charging
    and turning cost nothing;
  - an empty tank: 10% of top speed, no cruise charge, turning still works;
  - a Shipyard launch fills the tank; a pad launch burns 10 and is refused under 10;
  - refuelling fills at 5 to 2 as far as storage allows, at a pad, beside a Shipyard, or docked,
    and nowhere else (not in flight, not scouting); landing and docking alone change nothing;
  - each repair takes 1 Hull Plate for up to 25 hull, refused at full hull or with no plates;
  - damage: a hit under 10 m/s costs nothing; a static hit at 60 m/s costs 2; a small dynamic rock
    costs its share;
  - a wreck: the hold emptied into a pod at the wreck, towed to the nearest station or base with
    room, 10 hull and at least 30 Fuel, upgrades kept; with nowhere, at rest at Home's launch
    point; an empty hold leaving no pod;
  - recovering: only in range, slow, and not cruising; the pod's contents into the hold as far as
    it has room, the rest kept; an emptied pod gone; a pod as a lockable point of interest;
  - a save keeps the pods;
  - a save in space keeps fuel and hull; an older save loads full.
- Integration scenarios: a new `fuel-and-hull` (the gauges on the cockpit screens and, in the
  outside view, the HUD; empty the tank with `setShip` and fail to cruise; wreck with `setShip` and
  land at Home's Shipyard with the toast; Repair and Refuel from the Shipyard's panel; back to "Lost
  cargo" and recover it; hits and the station's panel are covered by the sim tests), and
  `cargo-hold`, `station`, `cruise`, `outposts` rechecked.
- The headless check, and a windowed look at the gauges in both views, the panel rows, the
  wreck's toast, and the pod.

## Decided in review

- **OQ2, the numbers:** a 300 Fuel tank, 0.15 Fuel a second cruising, 1 Fuel per 250 m/s of
  thrust, 100 hull, damage a tenth of the first draft (`(speed - 10) x 0.04`, so a full-speed
  crash costs about 20), and 1 Hull Plate per 25 hull (a full repair is 4 plates, as the 4 Hull
  Sections of the ship's bill suggest).
- **OQ5, the wreck's cargo:** left floating at the wreck in a cargo pod to come back for.
- **OQ1, the fuel:** one gauge. Once aboard it is just fuel.
- **OQ3, automatic or by hand:** by hand, from a Refuel and a Repair button, so a scratch of 2
  hull never spends a whole plate unasked.
- **OQ4, the pad launch:** 10 Fuel from the tank.
- **OQ6, a Fuel Tanks upgrade:** later, with the other upgrades.
- **OQ7, one changeset or two:** one.
- **The cockpit gauges** (asked for during implementation): in the cockpit, Fuel and Hull are the
  console's left and right screens; the HUD shows them only in the outside view.
