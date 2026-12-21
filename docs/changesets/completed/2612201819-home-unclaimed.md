# Home Starts Unclaimed in Space

- Status: Implemented
- Id: 2612201819-home-unclaimed
- Depends-on: 2612201733-outpost-kit

## Summary

New Game "In space" no longer gives Home an HQ. Home is generated the same way as before, but
with no base, like any planet the ship has not settled. Landing on Home scouts it as on any other
new planet: the ship hovers and flies over the ground, L leaves for orbit, and B deploys the
Outpost Kit from the hold. The player can settle Home or any other landable planet with the one
kit.

## Motivation

The "In space" start exists to try the space game. With an HQ already on Home, the kit had one
real use, settling another planet. Starting with no base anywhere makes the first landing the
same choice everywhere: scout, pick a spot, and deploy, Home included. It also removes the one
place where a planet with no Landing Pad gets special treatment on landing.

## Design

### The start

- **`Session.NewInSpace(seed)`** builds Home's world with `WorldSettings.Scouting` (the same
  seed, def, spawn, and terrain; the ground where the HQ would stand stays clear, as on any
  scouted world). It is unchanged otherwise: the ship is at the launch point over Home, one
  Outpost Kit is in the hold, no launch is counted, and Home counts as left at tick 0.
- **`Session.NewOnPlanet(seed)`** (New Game on the planet, Learn to Play, the bots, the demo
  save) is unchanged: Home has its HQ.

### Landing on Home

- Landing on Home while it has no base works as for any scouted planet. The ship comes down over
  the spawn and the HUD reads "Scouting Home". The catch-up for the flight only moves Home's
  time of day, and no away summary opens.
- Deploying the kit on Home founds the base the usual way: the HQ, its Landing Pad with the ship
  on it, and the kit's stock (50 Wood, 50 Stone, 35 Iron). From then on Home is a planet with a
  base, as in an "On the planet" game, except that it also has a Landing Pad.
- Leaving Home without deploying keeps what was explored, as on any planet.

### What stays

- `CannotLand` already lets the ship land on Home and on any scouted planet, so it does not
  change.
- Saves already store `Scouting` per planet, Home's included, so nothing is added to the format.
- With one kit, settling another planet first leaves Home unclaimed until a kit is made there and
  carried back. That is accepted: "In space" is a testing start.

## Code changes

- `Telaelus.Sim.Sessions`: `NewInSpace` makes Home with `Scouting` (a `Simulation` from
  `WorldSettings.Generated(seed)` with `Scouting = true`), not by way of `NewOnPlanet`.
- Nothing in the presentation: the scouting HUD, the kit ghost, and B and L already work on any
  scouted planet.

## Blueprint updates

- `space.md`: `NewInSpace` (Home with no base, one kit), and "Scouting" (Home too).
- `testing.md`: the `space-start` scenario and the session tests below.
- `game-plan.md`: one line under the Outpost Kit entry.

## Verification

- Sim tests (`SessionTests`, `OutpostTests`, `CargoHoldTests`):
  - "In space" makes Home with no buildings, `Scouting`, and the same spawn and terrain as an
    "On the planet" game of the same seed.
  - Landing on Home scouts it over the spawn.
  - Deploying the kit on Home founds a base there.
  - Tests that use the "In space" start and expect Home's HQ are updated to deploy the kit first.
- Integration scenarios:
  - `space-start` lands on Home and expects "Scouting Home" with no HQ, then deploys the kit and
    expects the HQ, pad, and stock.
  - `cruise` and `outposts` (which start in space) are rechecked. `outposts` lands on Home last,
    after spending its kit on III, and now expects "Scouting Home" with "B: needs an Outpost Kit
    in the hold" and no buildings.
- The headless check, and a windowed look at "Scouting Home".

## Decided in review

- **OQ1:** "In space" keeps one kit, so the player settles Home or another planet first.
