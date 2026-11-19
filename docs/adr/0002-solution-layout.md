# ADR-0002: Solution layout and dependency direction

- **Status:** Accepted
- **Date:** 2026-11-19
- **Requirements:** QUAL-001, QUAL-009

## Context

The brief suggests `Factory.Core`, `Factory.Connectors`, `Factory.Executors`,
`Factory.Web` and one test project, with `IExecutor` in `Factory.Executors`.
The run planner and scheduler (Core/Web) must call executors, and the
security property says executors never see connectors or tokens.

## Decision

- `Factory.Core` holds the domain model and **all ports**: `IIssueTracker`,
  `ISourceControl`, `IBuildServer`, `IExecutor`, `IAuditLog`, plus the context
  bundle and execution result types. It references no other project and no
  infrastructure package.
- `Factory.Persistence` is an additional project for EF Core (`FactoryDbContext`,
  migrations, `EfAuditLog`), so Core stays free of EF and tests can use the
  database without the web host.
- `Factory.Connectors` and `Factory.Executors` each reference only Core. In
  particular **Executors never references Connectors** (QUAL-001).
- `Factory.Web` is the composition root and the only project that references
  everything.
- One test project, `tests/Factory.Tests`.

`ArchitectureTests` enforces these references (project files and compiled assemblies).

## Alternatives

- `IExecutor` in `Factory.Executors` as suggested: Core's planner would then
  depend on the executors project, or the planner would have to live in Web.
- EF Core inside `Factory.Core`: fewer projects, but the domain would carry EF
  dependencies and the architecture test could not keep Core clean.

## Consequences

Adding a connector or executor never touches Core's dependencies. Participants
find every extension point in `Factory.Core/Ports` and `Factory.Core/Execution`.
