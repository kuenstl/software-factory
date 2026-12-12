# ADR-0068: Runs on main are never cancelled

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-017, QUAL-011

## Context

ADR-0042 cancels a running CI run when a newer commit arrives, on pull requests and on `main`
alike. Since ADR-0067 every run on `main` builds the desktop installers, and the installers are
taken from `main`'s runs. Merges often come minutes apart, so a run on `main` was cancelled by
the next merge before its desktop jobs finished, and no run had installers.

## Decision

This supersedes the `concurrency` bullet of ADR-0042; the rest of ADR-0042 stands.

- The concurrency group stays per pull request, or per ref for pushes to `main`.
- `cancel-in-progress` is true for pull requests only. On `main` a running build always
  finishes. A newer commit waits for it; when several commits wait, GitHub keeps only the
  newest pending run and cancels the older pending ones, so the latest `main` commit is always
  built.

## Alternatives

- **One group per commit on `main`:** every commit gets installers, but merges in a row start
  several hour-long desktop builds in parallel.
- **Keep cancelling on `main`:** cheapest, but a busy day leaves `main` without installers.

## Consequences

Every run on `main` that starts also finishes, with its installers. After a burst of merges the
newest commit is built once the running build ends, so its installers can take up to two build
times. Intermediate commits of the burst may show a cancelled (never started) run.
