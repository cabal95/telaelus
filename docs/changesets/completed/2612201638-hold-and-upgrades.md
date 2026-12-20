# The Hold and Upgrades

- Status: Implemented
- Id: 2612201638-hold-and-upgrades
- Depends-on: 2612201531-station

## Summary

The second half of Part B, Milestone 4. The Scout gets a **cargo hold** (25 Cargo by hold
weight). The player loads and unloads it on any planet the ship stands on, and at a station while
docked, so goods can go from planet to planet in the ship, and from a planet's station to wherever
the ship flies. While docked, the player **fits upgrades** to the ship from parts in the
station's storage: **Cargo Racks** (a bigger hold) and **Thrusters** (faster flight), two levels
each. This is what the station's storage is for: cargo launched up becomes upgrades, or rides on
to another planet.

## Motivation

The Station changeset sends cargo up, but nothing comes back out: a station's storage only
fills. Outposts start with the kit's 50 Wood, 50 Stone, and 35 Iron and nothing else can reach
them. The game plan's Part B rests on planets supplying space and each other; the hold is how
goods move once launched, and the milestone names upgrades (thrust, cargo space) as what the
station gives the ship. The old Cargo draft (orbit caches and a hold) is replaced: launches go only
to stations, and this changeset keeps its hold and adds the station's half.

## Design

### The hold

- `ShipDef.HoldCapacity`: the Scout's is 25 Cargo. The hold (`CargoHold`, in `Telaelus.Sim.Space`,
  keyed by the shared `ResourceType`, so the seam holds) is a list of amounts in the order first
  loaded, with `Used`, `Free`, `Capacity`, `RoomFor(type)`, `Add`, and `Take`. Every unit takes up
  its **hold weight** (`ResourceDefs.HoldWeight`, resources.md): a Cargo resource its Cargo
  weight, a Bulk, Fluid, or Secure resource 0.5. Water cannot go aboard.
- **It belongs to the ship,** and the session keeps it: in space, standing on a planet (on a pad,
  at a Shipyard, or beside the HQ), docked, and through every launch and landing. It does not weigh
  anything in the flight model.
- **On a planet** (`Session.LoadHold(type, amount)`, `UnloadHold(type, amount)`), while the
  player is on the planet the ship stands on: loading takes from storage only what is there and
  what fits; unloading adds only what storage has room for (`RoomFor`, resources.md) and leaves the
  rest aboard, so the hold is never a way past a storage limit. Whole units only.
- **No weight in flight:** a full hold flies like an empty one.
- **At a station** (`Session.LoadFromStation`, `UnloadToStation`), while docked there: the same
  between the hold and the station's storage (its 100 Cargo pool).
- **Nothing else moves cargo:** no transfers while flying, at a pad the ship is not on, or from a
  planet the player is not on. The outpost kit stays free and automatic (its own changeset later).

### The Hold section

- In the panel of whatever the ship stands at (its Landing Pad, its Shipyard, or the HQ when it
  stands beside the HQ), and in the station's panel while docked: "Hold 12 / 25 Cargo", then a
  row per carriable resource that is aboard or in that storage (discovered, for a planet): its
  icon and name, the amount there and aboard, and a quantity picker as the crafting queue's ("-",
  the amount, "+", repeating while held; stepping 1, up to what could move) with **Load** and
  **Unload** (off when they would move nothing). "Unload everything" under the rows empties what
  fits. The rows are in the hold's order first, then the rest by tier.
- **In space** the HUD shows the hold's fill beside the altitude ("Hold 12 / 25").

### Upgrades

- **Fitted only while docked,** from the docked station's storage, at once (no fitting time, and
  nothing needed but the bill). Later, upgrades will need research of a new kind, done at a
  station with its own upgrade tree; that is a changeset of its own. The
  station's panel gets an **Upgrades** section: each upgrade's current level, what the next level
  gives, its bill with "have / need" against the station's storage, and **Fit**, enabled while the
  bill is there. Fitting takes the bill. Upgrades are never removed, and there is one ship, so the
  levels belong to the session (`ShipUpgrades`).
- **Cargo Racks** (placeholders):
  - level 1: hold 50. Bill: 6 Aluminum Frame, 4 Steel Beam (30 Cargo).
  - level 2: hold 75. Bill: 6 Aluminum Frame, 4 Composite Panel, 2 Machine Parts (28 Cargo).
- **Thrusters** (placeholders):
  - level 1: the top speed x 1.25. Bill: 2 Thruster Assembly, 4 Machine Parts (20 Cargo).
  - level 2: the top speed x 1.5. Bill: 2 Thruster Assembly, 1 Fuel Tank, 2 Electric Motor (30
    Cargo).
  - The top speed sets both flight and the cruise drive (below). The
    ship's numbers come from the Scout's def with the upgrades applied (`ShipDef.With(upgrades)`),
    so a fitted ship flies the new way at once.
- Each bill fits in one Cargo Launcher payload and in a station's 100 Cargo, so a planet with a
  Fabricator and an Assembly Plant can send one up.
- The station's spare power (35) is not used by upgrades; modules and upgrade bays that draw it
  are later work.

### Speed: a top speed and the time to reach it

- A ship type states its speed as two numbers of its own: its **top speed** (`ShipDef.TopSpeed`)
  and the **time to reach it** from rest (`ShipDef.TopSpeedSeconds`). Its forward acceleration is
  the one over the other, so it has no number of its own. The Scout: 500 m/s in 8 1/3 s (60 m/s², as
  today). A hauler would take much longer to reach its top speed, a light fighter much less.
- **The cruise drive scales with the top speed.** Its numbers are stated for a ship of 500 m/s
  (`CruiseDrive.ReferenceSpeed`), and a ship cruises at its top speed over 500 times them: the
  distance to the nearest arrival sphere over 6 s, at least 1,350 m/s and at most 2.0e9 m/s. The
  time to reach top speed does not touch the cruise drive.
- **Thrusters multiply the top speed:** level 1 by 1.25, level 2 by 1.5. The time to reach it is
  unchanged, so the acceleration rises with it.

  | | Scout | Thrusters 1 | Thrusters 2 |
  |---|---|---|---|
  | Top speed | 500 m/s (today's) | 625 m/s | 750 m/s |
  | Forward acceleration (8 1/3 s to top speed) | 60 m/s² (today's) | 75 m/s² | 90 m/s² |
  | Cruise: the distance to the nearest sphere over | 6 s | 4.8 s | 4 s (today's) |
  | Cruise: least and most speed | 1,350 m/s, 2.0e9 m/s | 1,690 m/s, 2.5e9 m/s | 2,025 m/s, 3.0e9 m/s |
  | Trips from Home | about 3.3 to 4.4 min | about 2.6 to 3.5 min | 2.2 to 2.9 min (today's) |

- **Flight is unchanged for the stock Scout; cruising is 50% slower** than today, and Thrusters 2
  bring it back to today's. Leaving Home sideways from the launch point, slow today (about 30 s
  near 2,000 m/s), takes about 45 s.
- A tick still never moves the ship past a quarter of the gap to the next sphere, so a faster
  drive never overshoots one.
- The charge (3 s), the lock angle, strafing, turning, and docking are unchanged.

### Saving

- The session save holds the hold's contents (`Hold`, type and amount in order) and the upgrade
  levels (`Upgrades`). Older saves load with an empty hold and no upgrades.

## Code changes

- `Telaelus.Sim.Space`: `CargoHold`; `ShipDef.HoldCapacity`, `ShipDef.TopSpeedSeconds` (in place of
  `ForwardAccel`), and `ShipDef.With(upgrades)`; `CruiseDrive` scaling its speeds by the ship's top
  speed over `ReferenceSpeed`;
  `ShipUpgrade` (Cargo Racks, Thrusters) with levels, effects, and bills; the station's storage
  gains `Take`.
- `Telaelus.Sim.Sessions`: the hold and the upgrade levels, `LoadHold`, `UnloadHold`,
  `LoadFromStation`, `UnloadToStation`, `TryFit(upgrade)`; the ship made from the upgraded def;
  save data.
- `Telaelus.Sim.Planets`: a public way to take from and add to storage within its limits, used by
  the session (the planet still never names space).
- Presentation: the Hold section (building panel and station panel), the Upgrades section, the
  HUD's hold line.

## Blueprint updates

- space.md: the hold, transfers, upgrades, top speed and the time to reach it (the Scout's
  table), and the cruise drive's speed, the session's part, the HUD and the station's panel.
- buildings.md: the Hold section in the Landing Pad's, Shipyard's, and HQ's panels.
- resources.md: hold weight's second use.
- presentation.md: the Hold and Upgrades sections.
- saving.md: the hold and upgrades.
- testing.md: the new tests and scenario.
- game-plan.md: Milestone 4 done; what it settled.

## Decided in review

- **The hold:** the Scout's is 25 Cargo; Cargo Racks make it 50, then 75.
- **Upgrades:** fitted at once from the station's storage, with nothing but the bill. Station
  research with its own upgrade tree comes later.
- **Transfers** use a quantity picker, as the crafting queue's.
- **A full hold does not slow the ship.**
- **The outpost kit as cargo** is the next changeset.
- **Thrusters speed up the cruise drive too,** not only flight, through the ship's top speed. A
  ship type states its top speed and its own time to reach it (a hauler slow, a fighter quick);
  the cruise drive's numbers are stated for 500 m/s and scale with the top speed. The Scout's
  flight stays as it is; cruising is 50% slower than today, and Thrusters 2 bring it back to
  today's speed.

## Implementation notes

- **The Scout's time to top speed is 8 1/3 s,** not the 8 s the draft said: today's 60 m/s² at
  500 m/s is 8 1/3 s, and keeping it exactly keeps the stock Scout's flight as it was. Thrusters
  then give 75 and 90 m/s² (the draft's table said 78 and 94).
- **Where the ship stands** is the planet's `ShipStandsAt`: the Landing Pad it is on, else (a
  ship landed at a Shipyard or beside the HQ) the first built Shipyard, else the HQ. Home has no
  ship standing before the first launch, so no Hold section until the ship has flown and landed.
- **The quantity picker** starts at 10 and runs from 1 to the most that could move either way (a
  load or an unload); Load and Unload each move what they can of it.
- **The Hold section is one control** (`HoldSection`) used by the building panel
  (`BuildingDetailHold.cs`; the panel already used "hold" for a processor's Hold mode, so its
  members are `ShipHold...`) and the station's panel.
- **Sand can go aboard** (0.5 Cargo a unit); only Water cannot (`Carriable`).
- **No scenario retiming was needed:** `cruise` and `outposts` still pass with the slower stock
  cruise (their waits were long enough), and `station` now checks the station's panel line by line
  (the panel gained the Hold and Upgrades sections).

## Verification

- Sim tests: the hold's room, limits, and order; loading takes only what storage has and the hold
  fits; unloading leaves what storage cannot take; the same at a station, only while docked; no
  transfers in flight or away from the ship; the hold through launch, landing on another planet,
  relaunch, and save and load; each upgrade's bill taken only when the station holds it, levels in
  order, the hold's capacity and the flight numbers changed at once and after a load; the
  acceleration from the top speed and its time; the cruise speed at 500 m/s and at 750 m/s
  (today's), and trip times at the Scout's; older saves
  load with an empty hold and no upgrades.
- A scenario: on Home with seeded stock, load the hold at the Shipyard; launch, dock at Home
  Station (seeded with Thruster parts), unload some of the hold, fit Thrusters 1 and see the top
  speed rise; load from the station; fly to III, land, and unload into the outpost's storage;
  screenshots of the Hold section on the planet and at the station, the Upgrades section, and the
  HUD.
- The integration tests (the `cruise` and `outposts` scenarios retimed for the slower stock
  cruise), the bot tests (no change to their runs), and the headless check.

### Results

- Sim tests: 656 pass (12 new in `CargoHoldTests`, 1 new in `CruiseDriveTests`).
- The `cargo-hold` scenario passes windowed and headless; its screenshots show the Shipyard's
  Hold section, the HUD's hold line, the station's panel with the Hold and Upgrades sections
  before and after fitting Thrusters 1, and III's Landing Pad panel before and after Unload
  everything.
