# System Sample Tolerance

- Status: Implemented
- Id: 2612261230-system-sample-tolerance
- Depends-on: 2612261013-barren-without-grassland

## Summary

The test that generated systems never move compares 50 systems with a recorded sample, within a
small tolerance, in place of an exact hash of every digit.

## Motivation

The hash was recorded on Windows arm64 and fails in the GitHub build on Linux x64. It covers every
digit of every number, and the last digits of sines, cosines, and powers differ between processors
and operating systems. Between arm64 and x64 on Windows, 3,036 of about 279,000 lines differ, by less
than 1 mm, with every name, kind, and count the same. No single hash can pass everywhere, and the
failing step also keeps the Bots and integration tests from running in the build.

## Design

- **The sample** is `Fixtures/systems.txt`: the same 50 systems, one line per system, planet, field,
  patrol, and listed rock. A field lists its first, middle, and last rock, and counts all of them
  and the dynamic ones. A field's rocks come from one random stream, so a draw added or lost moves
  the last rock.
- **A line** is "words | positions | other numbers". Words (names, kinds, counts, indexes) match
  exactly, positions and sizes within 1 cm, and other numbers (rotations, looks, velocities) within
  0.0001.
- **A mismatch** names the first line that differs and writes what was made to `systems.actual.txt`
  beside the built sample. When the change is meant, that file replaces the sample, and
  `SaveFormat.Version` goes up as before.

The generator and saves do not change. Rounding before hashing was rejected: a value near a rounding
boundary still flips. So was the generator having its own sines and powers: it is a larger change,
and differences this small move nothing a player or a save can tell.

## Code changes

- `SystemGeneratorTests.TheSameKey_MakesTheSameSystem_Always` compares with the sample; a new theory,
  `ASampleLine_MatchesNearNumbers_AndExactWords`, checks the comparison itself.
- New `src/Telaelus.Sim.Tests/Fixtures/systems.txt`, copied to the output by the project's existing
  `Fixtures/**` item.

## Blueprint updates

- `space.md`, "Always the same, for a build": the recorded sample, and why it has a tolerance.
- `testing.md`, `SystemGeneratorTests`: what is compared, how closely, and how to record it again.

## Verification

- `dotnet test src/Telaelus.Sim.Tests` passes.
- The sample test passes under both the arm64 and the x64 runtime on Windows.
- Small changes to the generator, made in a scratch copy, fail the sample test.
- The GitHub build's sim tests pass on Linux x64 (seen only after a push).
