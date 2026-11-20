# ADR-0005: xUnit and Reqnroll in one test project; documentation checks as tests

- **Status:** Accepted
- **Date:** 2026-11-19
- **Requirements:** QUAL-008

## Context

The brief asks for xUnit, and Gherkin acceptance tests tagged with REQ IDs
("Reqnroll or similar"). agent-pipeline checked documentation consistency with
bash scripts; workshop participants use Windows.

## Decision

- xUnit 2.9 with `Reqnroll.xUnit` 3.3 in `tests/Factory.Tests`. Features in
  `Acceptance/Features/*.feature` (tag `@REQ-###`, which becomes the xUnit
  trait `Category`), step bindings in `Acceptance/Steps/`. The generated
  `*.feature.cs` files are build output and git-ignored.
- Test names follow `Method_WhenCondition_ShouldResult`.
- Requirement/traceability/ADR consistency is checked by
  `Documentation/DocumentationTests` in C#, so `dotnet test` is the single
  command on every OS.
- Integration tests host the app with `WebApplicationFactory` in demo mode,
  each with its own data folder.

## Alternatives

- xUnit v3 with `Reqnroll.xunit.v3`: newer, but less material for participants
  today; switching later is mechanical.
- Bash scripts as in agent-pipeline: need Git Bash or WSL on Windows.

## Consequences

`dotnet test --filter Category=REQ-001` runs the acceptance scenarios of one requirement.
