# World Survey Tool

- Status: Implemented
- Id: 2611271909-world-survey-tool

## Summary

A console tool, `src/Telaelus.Survey`, prints what world generation puts in a grid of chunks
centered on the spawn chunk: each chunk's field count, its biome mix, its fields by type with
their share, and its motherlode, then the grid's totals. It reads the seed from a save or takes
one on the command line, so a developer can check a live world's spawn rates without playing it.

## Motivation

Rare deposits (Quartz, Sulfur) can go unfound for a long play session, and there was no way to
tell whether the world has none nearby or the player has not reached them. Generation is a pure
function of the seed, so a tool can answer that directly.

## Design

- **Usage:** `dotnet run --project src/Telaelus.Survey -- (--seed <n> | --save <name or path>)
  [--radius <r>] [--find <resource>]...`. `--save` takes a path to a `.save` file or a save name in the game's saves
  folder (`%APPDATA%/Godot/app_userdata/Telaelus/saves`). `--radius` is the number of chunks on
  each side of the spawn chunk (default 2, a 5 x 5 grid).
- **The world:** `new WorldGenerator(seed, PlanetDefs.Starter)`, the same construction the game
  uses, so spawn, starter set, and every chunk match the game exactly. A save whose world is not
  generated is refused.
- **Per chunk:** coordinates and offset from the spawn chunk, field count (rolled fields plus the
  starter set), biomes by cell count and share, fields by type and share (largest first), and any
  motherlode with its yields and minimum-corner cell.
- **Totals:** the grid's field count, biome shares, each resource's count and share, and
  motherlodes by kind.
- **Find:** each `--find <resource>` (repeatable; the enum name or display name, ignoring case and
  spaces, so `quartz`, `Iron Ore`, and `IronOre` all work) adds a list after the totals of every
  field of that resource in the grid, nearest the spawn first: its map cell, chunk, offset from
  the spawn cell, straight-line distance in map cells, biome, and whether it is a starter-set
  field. Motherlodes in the grid that yield the resource follow, with their cell and distance. An
  unknown resource name prints the valid names and exits with code 2.
- It reads only; it writes nothing and runs no simulation ticks.

## Code changes

- `src/Telaelus.Survey/Telaelus.Survey.csproj`: a net8.0 console app referencing `Telaelus.Sim`.
- `src/Telaelus.Survey/Program.cs`: argument parsing, save lookup, and the report.
- `Telaelus.slnx`: lists the new project.

## Blueprint changes

- `world-generation.md`: a "Survey tool" subsection under Current state describing the command
  and what it prints.
- `CLAUDE.md`: a line under "Building and running" with the survey command.

## Verification

- `dotnet build Telaelus.slnx -c Debug` builds with no errors.
- `dotnet run --project src/Telaelus.Survey -- --save "Save 1"` prints a 5 x 5 report whose spawn
  cell matches the save's world.
- `... --save "Save 1" --find quartz --find Sulfur` lists 21 Quartz and 25 Sulfur fields, matching
  the totals, sorted by distance; `--find bogus` exits with code 2.
- `dotnet test src/Telaelus.Sim.Tests` passes (no sim code changes).
