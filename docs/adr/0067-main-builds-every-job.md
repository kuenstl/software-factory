# ADR-0067: Main builds every job

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-017, QUAL-011

## Context

ADR-0066 runs each CI job only for the changes it checks, on pull requests and on pushes to
`main` alike. On `main` that means most runs carry no installers: the desktop job runs only when
`desktop/` changed, so the newest backend and UI reach a desktop installer only by a manual run.
The installers are meant to be taken from `main`'s latest run.

## Decision

The change filter applies to pull requests only. A push to `main` (and a manual
`workflow_dispatch` run) has no pull request base, so the `changes` job sets every output to
true and the `build`, `ui` and `desktop` jobs all run. Every run on `main` therefore uploads
the Windows and Ubuntu installers built from that commit. Pull requests keep ADR-0066's filter.

This supersedes ADR-0066 for pushes to `main`.

## Alternatives

- **Keep the filter on `main` and start runs by hand for installers:** easy to forget, and the
  latest `main` run would rarely hold installers.
- **A separate release workflow:** a second place to keep the desktop build steps in step with
  CI, for no gain while `main` is the release channel.

## Consequences

Each merge to `main` costs a full run, including the Windows and Ubuntu desktop builds (up to an
hour), and the latest successful run on `main` always has `desktop-Windows` and `desktop-Linux`
artifacts (kept 14 days). A packaging break caused by a backend change, which ADR-0066 let slip
through pull requests, now shows up on `main` right after the merge.
