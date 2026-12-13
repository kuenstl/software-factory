# ADR-9x4h: Mutation testing with Stryker.NET on the changed files

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-bgg8, REQ-013, QUAL-013

## Context

ADR-0013 kept mutation testing a no-op extension point (`IMutationTester`, REQ-013 AC3). Teams ran
Stryker.NET and FsCheck by hand. The agent cannot do it for them: it has no network, and the files
that add a package or a tool (`Directory.Packages.props`, `dotnet-tools.json`) are protected paths
(ADR-0018). A full mutation run of a repository takes far longer than a night run's verification.

## Decision

This supersedes the point "Mutation testing stays a no-op extension point" of ADR-0013; the rest of
ADR-0013 stands.

- The orchestrator runs Stryker.NET during verification (`StrykerMutationTester`), in the same
  checkout that ran the tests (RISK-004 already covers running the agent's code there, with the
  environment without secrets, QUAL-001). It mutates only the non-test `.cs` files the patch adds
  or changes, passed as absolute paths to `--mutate` (repository-relative paths match nothing;
  see `docs/api-notes/stryker.md`).
- Stryker comes from the repository's own tool manifest (`dotnet tool restore`), so its version is
  the team's choice and is fixed by a commit; the command and the test project folder are host
  options (`Factory:Mutation`), like the scenario project (ADR-0085).
- A run type opts in with `mutationTesting: true`. `mutationThreshold` flags a run below it for the
  reviewer; it never fails the run, and a Stryker that cannot run reports "not run" with its reason.
  A weak score is a reason to look, not proof the change is wrong.
- Property tests use FsCheck (`FsCheck.Xunit`), which must already be in the product's test project.
  The demo repository has it; a skill tells the agent to use it only when it is there.
- The factory's own code is mutation-tested by a separate, scheduled CI workflow on `Factory.Core`
  with a break threshold that only goes up (QUAL-013), and has FsCheck properties for its pure
  functions.

## Alternatives

- Stryker's `--since` against the base commit: it diffs against a committed target, while the
  verification checkout holds the patch uncommitted; explicit files are simpler and testable.
- Failing a run below the threshold: mutation scores on a few changed lines are noisy, and a failed
  run is thrown away; a flag keeps the change and puts the judgement with the reviewer.
- Mutation testing on every pull request of the factory: one run of `Factory.Core` takes many
  minutes, too long for the build of every change.

## Consequences

- Verification of a run type with mutation testing takes longer: Stryker builds the test project
  again and runs the covering tests once per mutant (about 30 seconds for one file of the demo).
- The orchestrator needs NuGet access for `dotnet tool restore`, as it already does for `dotnet test`.
- A repository without the tool or without FsCheck gets "not run" and example tests, never a
  failure.
