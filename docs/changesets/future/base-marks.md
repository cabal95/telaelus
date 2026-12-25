# Base Marks

- Status: Future (parked; not approved)
- Id: (assigned when Implemented)
- Depends-on: 2612251213-system-identity

## Summary

In space, the marker of every planet where the player has a base shows a small picture of the HQ
beside its name.

## Motivation

- System Identity removes the name "Home". That name also told the player which planet to fly back
  to; without it, "I, Temperate" and "III, Barren" read alike.
- A player with outposts has never been able to tell from space which planets they have settled.

## Design

- **Which planets.** A planet the player has landed on that has a base. One only scouted has none,
  and shows no mark until a kit is deployed there.
- **One picture for every base:** the HQ's (`hq`), already among the UI icons. A base founded from
  an Outpost Kit has an HQ too, so the picture is true of both. The `outpost` picture is not used:
  it shows the Outpost building, a drop-off that any base can have several of.
- **Where.** To the left of the marker's label, 20 UI units square with a 4-unit gap, level with
  the label's first line. The dot stays where it is, on the planet.
- **Layout.** The label and its picture are placed as one block, so the rules for markers still
  hold: centered under the dot, kept on screen, clear of the bottom band, never overlapping another.
- **States.** The picture keeps its own colors. It goes to 60% opacity when the marker is pinned to
  the screen's edge, as the label dims, and fades with the marker in a fight. A locked or aimed
  marker still shows by its accent dot and label.
- **Whose.** Marks show the player's own bases. How another player's base looks waits for
  multiplayer.

Out of scope: marks on stations (their names already say what they are), marks on the galaxy map,
and any change to landing.

## Code changes

- `src/Telaelus.Sim/Sessions/Session.cs`: `bool HasBase(int planet)`: whether the player has landed
  on the planet and is not still scouting it (`Simulation.Scouting`). Nothing new is saved.
- `src/Telaelus/Presentation/Space/FlightHud.cs`:
  - It is given the UI icons when made, and `Refresh` the session's `HasBase`.
  - Each marker gains a picture, hidden unless its point is a planet with a base. It is read every
    refresh, so a base founded since the markers were made shows without making them again.
  - Label placement uses the picture and label together as the rectangle.
  - `BaseMarks` lists the marks shown, for the snapshot.
- `src/Telaelus/Testing/StateSnapshot.cs`: `space.baseMarks`, the names of the planets marked.

## Blueprint updates

- `space.md`: the mark, under the HUD's markers; `Session.HasBase`.
- `testing.md`: `baseMarks` in the snapshot, and the scenario below.

## Verification

- **Unit tests** (`OutpostTests`): `HasBase` is false for a planet never landed on and for one being
  scouted, true once a kit is deployed, true on the start planet of a normal game, and the same
  after a save and load.
- **Scenario** (`outposts.json`, extended): no marks at the start in space; still none after
  scouting a planet and leaving; after the kit is deployed there and the ship launches, `baseMarks`
  is that planet alone.
- **Scenario** (one that launches from a normal game): `baseMarks` is the start planet.
- **By eye,** windowed screenshots: the picture reads at 20 units over the planet and over dark sky,
  at the screen's edge, and with two labels close together. If the HQ's picture is unclear at that
  size, a simple icon of its own is made instead.
- `dotnet test src/Telaelus.Sim.Tests` and `dotnet test src/Telaelus.Integration.Tests` pass.
