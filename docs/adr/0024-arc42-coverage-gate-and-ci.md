# ADR-0024: arc42 documentation, a ratcheting coverage gate and CI

- **Status:** Accepted; coverlet.msbuild is superseded by ADR-0029, the CI triggers by ADR-0039
- **Date:** 2026-11-24
- **Requirements:** QUAL-008, QUAL-011

## Context

The factory is meant to follow the same engineering principles as the team's
other requirements-first repositories (zweitstift): requirements, Gherkin,
ADRs, arc42 and tested code. A comparison on 2026-11-24 found three gaps:

- Architecture lived in one `docs/architecture.md`. Milestone 1 chose that
  (`docs/reuse-from-agent-pipeline.md`), but no ADR recorded the choice, and
  there was no decision log to check the ADR index against.
- No coverage was measured. A coverlet run with migrations and generated code
  left out showed 88.5% line and 76.3% branch coverage of `src/`.
- Nothing ran the tests on a push; `dotnet test` was the only gate, and only
  when someone ran it. `dotnet format` reported unsorted usings in three files.

## Decision

- **arc42.** The architecture is documented in the twelve arc42 sections
  under `docs/architecture/arc42/`. The content of `docs/architecture.md`
  and `docs/risks.md` moved there (§3, §5, §6, §7, §8, §11). Each section
  stays short. `docs/architecture.md` is only a pointer. Every ADR gets a
  row in the §9 decision log as well as in `docs/adr/README.md`;
  `DocumentationTests` checks both, and that all twelve sections exist.
- **Coverage gate.** `coverlet.msbuild` in `tests/Factory.Tests`, switched
  on by `dotnet test SoftwareFactory.sln -p:CollectCoverage=true`. It
  measures the five `Factory.*` src assemblies and leaves out EF Core
  migrations and `[GeneratedCode]`/`[CompilerGenerated]` code. It fails
  when the total coverage drops below **88% line / 76% branch**, which is
  just below what was measured. The thresholds only go up: raise them when
  tests are added, and never lower them to go green. The target is 90% line.
- **CI.** `.github/workflows/build.yml` runs on every push and pull request.
  It runs `dotnet format --verify-no-changes` (migrations left out), the
  suite with the coverage gate, and the demo repository's tests.

Deliberate differences from zweitstift stay as they are: xUnit 2 with
`Assert` and a single test project (ADR-0005), and checks written as C# tests
rather than bash scripts.

## Alternatives

- **Keep one `architecture.md`:** shorter, but it has no place for runtime,
  deployment or quality goals, and no decision log to check.
- **A bash coverage script with ReportGenerator, as in zweitstift:** it
  needs Git Bash or WSL on Windows (the reason ADR-0005 gives for writing
  checks in C#), plus a second tool. coverlet's own threshold works with
  `dotnet test` on every OS.
- **100% coverage:** `CopilotSdkRuntime` only runs against the live Copilot
  service, and the Blazor page handlers need a component test host. That
  cost is out of proportion to the gain; the gaps are listed in arc42 §11.
- **The VS "Code Coverage" collector:** no threshold of its own.

## Consequences

- `dotnet test` stays fast; coverage is one property away and runs in CI.
- A change that lowers coverage fails CI, even if all its tests pass.
- A new ADR must be added in two places, and the test says which one is missing.
- The coverage thresholds are a number in `Factory.Tests.csproj` that has to
  be raised by hand.
