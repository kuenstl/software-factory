# ADR-0066: CI builds the desktop app only when it changes

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-017, QUAL-011

## Context

The `desktop` job (ADR-0038) is the most expensive part of CI: a Windows and an Ubuntu runner
each install Rust and the webview libraries, build the backend as sidecar, run clippy and the
Rust tests and bundle the installers, for up to an hour. ADR-0062 skips it only for ADR-only
changes, so every backend, UI or documentation change paid for two installer builds although
nothing in the desktop app changed.

## Decision

- The `changes` job gets a second output, `desktop`: true when the change touches `desktop/`
  (the Tauri app in Rust, the wizard pages, the sidecar script) or `.github/workflows/build.yml`.
- The `desktop` job runs only when `desktop` is true. The `build`, `ui` and `docs` jobs keep
  running for every change as before (ADR-0062 still skips `build` and `ui` for ADR-only changes).
- When the base commit is unknown (a new branch, a forced push) both outputs are true, as before.
- A manual run (`workflow_dispatch`) has no base and so builds everything, including the
  installers, for any branch.

## Alternatives

- **Also rebuild on changes to `src/`:** the sidecar is the backend, so a backend change does
  change the installer's contents. But the backend is already tested by `build` and `ui`; the
  desktop job only adds the packaging, which backend changes do not touch.
- **`paths` filters on the workflow trigger:** they skip the whole workflow, and a required
  check that never reports blocks the pull request; a skipped job inside a run counts as passed.
- **A third-party path filter action:** one more dependency for a one-line `git diff`.

## Consequences

Most pull requests finish without the Windows and Ubuntu runners. Installers built by CI exist
only for runs that changed `desktop/` or the workflow, or that were started by hand; to get
installers with a newer backend, start the workflow manually. A packaging break caused by a
backend change (for example a changed publish setting) shows up at the next desktop change or
manual run, not on the pull request that caused it.
