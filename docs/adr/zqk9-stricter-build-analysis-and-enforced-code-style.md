# ADR-zqk9: Stricter build analysis and enforced code style

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** QUAL-011

## Context

`TreatWarningsAsErrors` was already on, but with the default analysis level only compiler warnings
and a few default analyzers fired, and `.editorconfig` style rules (such as file-scoped namespaces)
were only checked in the IDE and by `dotnet format`, not by the build.

## Decision

- `Directory.Build.props` sets `AnalysisLevel=latest`, `AnalysisMode=Recommended` and
  `EnforceCodeStyleInBuild=true`. With warnings as errors, a violation fails the build.
- The findings in `src/` were fixed (invariant culture for parsing and formatting, `Regex.Count`,
  cached arrays, forwarded cancellation tokens, guarded logging).
- `.editorconfig` switches off, each with its reason: CA1848 (LoggerMessage delegates), CA1859
  (concrete types), CA1001 (process-lifetime semaphores), CA1068 (optional trailing parameters);
  in `tests/` the underscore test names (CA1707, AGENTS.md rule 8) and perf or culture hints;
  EF migrations are marked `generated_code`.
- The SHA-1 commit id of the in-memory Bitbucket fake carries a local `SuppressMessage` (not security).

## Alternatives

- `AnalysisMode=All`: hundreds of opinionated findings for little gain.
- Fixing every rule in tests: churn in files whose conventions are set by rule 8.

## Consequences

- New analyzer rules in a later SDK can fail the build until fixed or deliberately switched off here.
- Rules are never relaxed to go green without a reason written next to the setting.
