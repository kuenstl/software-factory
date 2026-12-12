# ADR-0066: CI runs each job only for the changes it checks

- **Status:** Accepted; pushes to main are superseded by ADR-0067
- **Date:** 2026-12-11
- **Requirements:** REQ-017, REQ-020, QUAL-011

## Context

ADR-0062 skips the build, UI and desktop jobs only when a change touches nothing but ADRs. Every
other change ran all of them: the .NET build with the coverage gate, the UI job (Svelte checks,
Vitest, Playwright against demo mode) and the `desktop` job, the most expensive part, where a
Windows and an Ubuntu runner each install Rust and the webview libraries, build the backend as
sidecar, run clippy and the Rust tests and bundle the installers, for up to an hour. A README
edit, a test-only change or a backend fix paid for all of it.

## Decision

The `changes` job compares the change with its base and sets one output per job:

- **`code`** (the `build` job: format check, .NET tests with the coverage gate, demo repository
  tests): any change except prose, that is Markdown at the repository root and files under
  `docs/`. Requirements (`docs/requirements/`), arc42 (except the generated decision log) and
  `THIRD-PARTY-NOTICES.md` still count, because the .NET documentation tests read them. Changes
  to `ui/` and `desktop/` count too: the .NET tests read UI sources and the Tauri app's Rust files.
- **`ui`** (the `ui` job): `ui/`, the backend Playwright runs against (`src/`), the factory
  configuration and demo repository it uses (`factory/`, `samples/`), the .NET SDK and package
  settings (`global.json`, `Directory.*.props`), `LICENSE` and `THIRD-PARTY-NOTICES.md` (copied
  by the UI build). A test-only, agent, TeamCity or desktop change skips it.
- **`desktop`** (the `desktop` job): `desktop/` (the Tauri app in Rust, the wizard pages, the
  sidecar script).
- A change to `.github/workflows/build.yml` runs everything. So does a run without a known base
  (a new branch, a forced push) and a manual run (`workflow_dispatch`), which builds the
  installers for any branch.
- The `docs` job (`node tools/docs/docs.mjs check`) runs for every change; it is cheap and
  covers what the skipped .NET documentation tests would have checked for ADRs.

## Alternatives

- **Also rebuild the desktop app on changes to `src/`:** the sidecar is the backend, so a
  backend change does change the installer's contents. But the backend is already tested by
  `build` and `ui`; the desktop job adds only the packaging, which backend changes rarely touch.
- **`paths` filters on the workflow trigger:** they skip the whole workflow, and a required
  check that never reports blocks the pull request; a skipped job inside a run counts as passed.
- **Skip the .NET tests for UI-only changes:** they read UI sources (no `{@html}`, the license
  notices, the routes), so a UI change can break them.
- **A third-party path filter action:** one more dependency for a few lines of `git diff`.

## Consequences

Documentation pull requests finish in a minute; most others skip the Windows and Ubuntu runners
and often the Playwright job. The lists in the `changes` job must grow when a job starts reading
a new part of the repository; a missed path shows up as a failure on `main` or in a manual run,
not on the pull request that caused it. Installers built by CI exist only for runs that changed
`desktop/` or the workflow, or that were started by hand; to get installers with a newer
backend, start the workflow manually.
