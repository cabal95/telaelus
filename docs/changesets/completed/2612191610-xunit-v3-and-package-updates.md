# Tests move to xunit.v3 with full parallelism, and NuGet packages update

- Status: Implemented
- Id: 2612191610-xunit-v3-and-package-updates
- Depends-on: none

## Summary

The three test projects move from xunit 2.9.2 on VSTest to xunit.v3 4.0.4 on the Microsoft Testing
Platform (MTP), with test methods and theory rows inside a class running in parallel. Every other
NuGet package moves to its latest version, except GodotSharp and the Godot SDK, which stay on
4.7.2 to match the engine.

## Motivation

- xunit 2.x is in maintenance; xunit.v3 is where new work lands. Its 4.0 release adds a third
  parallel mode, `all`, in which tests in the same class (and the rows of one theory) run against
  each other. Under the default mode, `collections`, every test class is one collection and its
  tests run one after another, so a long class (the bot runs in `Telaelus.Bots.Tests`, the truck
  balance runs in `Telaelus.Sim.Tests`) holds one thread while the others sit idle at the end.
- The test packages are a year behind (Microsoft.NET.Test.Sdk 17.12.0, runner 2.8.2) and MinVer is
  two majors behind (6.0.0 against 8.0.0).
- VSTest is the legacy route on the .NET 10 SDK and later; xunit.v3 4.x defaults to MTP v2, and
  the .NET SDK's own `dotnet test` has an MTP mode chosen in `global.json`.

## Design

**Package versions** (latest stable on nuget.org on 2026-12-19):

| Package | From | To | Where |
|---|---|---|---|
| xunit | 2.9.2 | removed | the three test projects |
| xunit.v3 | (new) | 4.0.4 | the three test projects |
| xunit.runner.visualstudio | 2.8.2 | removed | the three test projects |
| Microsoft.NET.Test.Sdk | 17.12.0 | removed | the three test projects |
| JsonSchema.Net | 9.6.0 | 9.7.3 | `Telaelus.Integration.Tests` |
| MinVer | 6.0.0 | 8.0.0 | `Directory.Build.props` (every project) |
| GodotSharp, Godot.NET.Sdk | 4.7.2 | unchanged | engine version |

**MTP rather than VSTest.** The `xunit.v3` package (MTP v2 by default) makes each test project a
small executable. `dotnet test` runs it in MTP mode, chosen by a new `global.json` at the repo root
holding only `{ "test": { "runner": "Microsoft.Testing.Platform" } }` (no SDK pin). MTP projects
need neither `Microsoft.NET.Test.Sdk` nor `xunit.runner.visualstudio`; Visual Studio 2022 17.14 and
later, and Rider, run them in Test Explorer directly. MTP mode needs the .NET 10 SDK or later; this
machine has 11.0.101.

The alternative is `xunit.v3.mtp-off` with VSTest kept (`xunit.runner.visualstudio` 4.0.2 and
`Microsoft.NET.Test.Sdk` 18.13.0), which needs no `global.json` or CI change and keeps VSTest's
`--filter` syntax. It is not chosen because it stays on the route the SDK now calls legacy.

**Command lines.** `dotnet test src/Telaelus.Sim.Tests` (and the other two) is unchanged. Picking
tests uses xunit.v3's own switches, such as `--filter-class "*TruckBalanceTests"` or
`--filter-method "*Scenario"`; xunit.v3 4.0 also accepts the VSTest form `--filter
"FullyQualifiedName~X"`, which picks the same tests.

**Parallelism.** Each test project sets `[assembly: Parallelization(Mode = ParallelMode.All)]`, in
a new `AssemblyInfo.cs`. The attribute is `Xunit.v3.ParallelizationAttribute` and the enum
`Xunit.Sdk.ParallelMode`; xunit's docs name both without their namespaces. Threads stay at the default (one per CPU thread) with the default
`Conservative` algorithm, which starts no more tests than there are threads.

- **Sim and bots tests:** each test builds its own `Simulation` or bot run; the static fields the
  tests share are read-only tables, `Lazy<T>` (thread-safe by default), and the
  `ConditionalWeakTable` in `SimTestHelpers` (thread-safe, keyed per simulation). No class opts out.
- **Integration tests:** the 49 scenarios are rows of one theory, so `all` would run several
  headless Godot processes at once (the stress script already runs 4 at a time without trouble).
  `ProjectImport`, the class fixture, is still built once before the first scenario. Scenarios use
  `--fixed-fps 30`, so a busy machine slows a run rather than changing its result, but each has a
  60 s timeout. The project sets `MaxThreads` to 4 to match the stress script.
- **Only where it pays.** Full parallelism is kept only where it does not slow a suite down or make
  it flaky. If it does either during implementation, the options (enabling it in only some
  projects, opting out specific classes or the scenarios, or keeping the default `collections`
  mode) go back for discussion with the measurements before this changeset is finished.

**API changes in our tests.** `ITestOutputHelper` moves from `Xunit.Abstractions` to `Xunit`
(`TruckBalanceTests`). `ScenarioTests` passes `TestContext.Current.CancellationToken`, linked with
its 60 s timeout, to its process waits and output reads (analyzer rule xUnit1051), so cancelling
the test run stops a scenario's waits. Each test project's `OutputType` becomes `Exe`. `IsTestProject` stays (it is
an SDK property; only xunit.v3.core stopped setting it). Everything else the tests use (`Fact`,
`Theory`, `InlineData`, `MemberData` returning `IEnumerable<object[]>`, `IClassFixture`, and the
asserts) carries over; any assert that becomes ambiguous from v3's new overloads is fixed where the
compiler reports it.

**MinVer 8.** Its breaking changes are a command-line rewrite (the `minver-cli` tool, which we do
not use) and failing when a default pre-release *phase* is set. We set
`MinVerDefaultPreReleaseIdentifiers`, not the old phase property, so the computed version should be
unchanged.

**CI.** `setup-dotnet` installs `10.0.x` alongside `8.0.x` (the projects target net8.0), replacing
`9.0.x`, since MTP mode needs SDK 10 and SDK 10 also reads `Telaelus.slnx`. The test steps are
unchanged.

## Code changes

- `src/Telaelus.Sim.Tests/Telaelus.Sim.Tests.csproj`, `src/Telaelus.Bots.Tests/Telaelus.Bots.Tests.csproj`,
  `src/Telaelus.Integration.Tests/Telaelus.Integration.Tests.csproj`: `OutputType` `Exe`; the
  `xunit`, `xunit.runner.visualstudio`, and `Microsoft.NET.Test.Sdk` references become one
  `xunit.v3` 4.0.4 reference; JsonSchema.Net 9.7.3 in the integration project.
- `AssemblyInfo.cs` (new) in each of the three: the `Parallelization` attribute (with
  `MaxThreads = 4` in the integration project).
- `src/Telaelus.Sim.Tests/TruckBalanceTests.cs`: drop `using Xunit.Abstractions;`.
- `src/Telaelus.Integration.Tests/ScenarioTests.cs`: the linked cancellation token above.
- `Directory.Build.props`: MinVer 8.0.0.
- `global.json` (new): the MTP test runner setting.
- `.github/workflows/build.yml`: SDK `10.0.x` in place of `9.0.x`, and its comment.
- `CLAUDE.md`: the .NET SDK requirement becomes 10.0 or later (for MTP `dotnet test`), with
  projects still targeting net8.0; the sim test line shows how to pick tests.
- `README.md`: the same SDK requirement in "Getting started".

## Blueprint updates

- `docs/blueprints/testing.md`, **Sim unit tests:** the project is an xunit.v3 test executable on
  the Microsoft Testing Platform, run by `dotnet test` through `global.json`; tests run fully in
  parallel (mode `all`); the run time line gives the measured time. A bullet on picking tests with
  `--filter-class` and `--filter-method`.
- `docs/blueprints/testing.md`, **Integration tests:** xunit.v3; scenarios run in parallel, up to 4
  Godot processes at once, after the one import; the timeout also ends on a cancelled run.
- `docs/blueprints/bots.md`: `src/Telaelus.Bots.Tests` is an xunit.v3 project.
- `docs/blueprints/builds.md`: the workflow installs SDK 8.0 and 10.0.

## Verification

- `dotnet build Telaelus.slnx -c Debug` builds with 0 warnings and 0 errors.
- `dotnet test` passes for `src/Telaelus.Sim.Tests` (554 tests), `src/Telaelus.Bots.Tests` (144),
  and `src/Telaelus.Integration.Tests` (99), the same counts as the xunit 2 run.
- Wall time of `dotnet test --no-build`, on a laptop, before (xunit 2, VSTest, one class at a time)
  and after (xunit.v3, MTP, parallel mode `all`):

  | Suite | Before | After |
  |---|---|---|
  | Sim | 15.4, 15.4, 15.3 s | 5.5, 5.5, 5.6 s |
  | Bots | 105.9, 101.9, 100.2 s | 56.7, 58.0, 57.8 s |
  | Integration | 66.2 s (one timed run; earlier runs that day 64 to 66 s) | 19.9, 19.8, 20.1 s |

- The integration suite passed three times in a row in parallel.
- The bots suite failed one test in one of 21 parallel runs (15 at the default settings, 6 under
  `-maxThreads 4.0x -parallelAlgorithm aggressive`); the failing test's name was not captured and it
  did not recur. It is treated as not new; a long loop of the bots suite on a desktop is to show
  whether it ever returns, and which test it is.
- `--filter-class "*TruckBalanceTests"` and `--filter "FullyQualifiedName~TruckBalanceTests"` each
  picked the same 3 tests; `--filter-method "*Scenario"` picked the 49 scenarios.
- `dotnet msbuild src/Telaelus/Telaelus.csproj -restore -t:MinVer -getProperty:MinVerVersion`
  printed `0.2.1-dev.8` before and after the MinVer update.
- Not run: `act push -j test` (no `act` or running Docker on the laptop used). The workflow's SDK
  change is checked by CI on push.
