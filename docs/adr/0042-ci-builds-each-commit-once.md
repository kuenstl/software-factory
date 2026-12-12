# ADR-0042: CI builds each commit once: pull requests, and pushes to main

- **Status:** Accepted; the concurrency rule is superseded by ADR-0068
- **Date:** 2026-12-09
- **Requirements:** QUAL-011

## Context

ADR-0024 runs `.github/workflows/build.yml` on every push and every pull
request. A commit pushed to a branch with an open pull request therefore
started the whole workflow twice, once for `push` and once for
`pull_request`: the same three jobs, including the Windows and Ubuntu
desktop builds, for the same code. That doubles the runner time and the
wait for a green check, and shows every check twice on the pull request.

## Decision

This supersedes the CI triggers of ADR-0024; the rest of ADR-0024 stands.

- `push` builds only `main`. Every other branch is built through its pull
  request (`pull_request`, all target branches).
- A `concurrency` group per pull request (or per ref for pushes to `main`)
  with `cancel-in-progress: true`: a newer commit cancels the run of the
  older one.

## Alternatives

- **Keep both triggers and skip duplicate runs with an action:** a
  third-party action for a problem a trigger filter solves.
- **Only `push`:** pull requests from forks would not be built, and the
  check would not run against the merge result.
- **Only `pull_request`:** `main` itself would not be built after a merge.

## Consequences

- One run per commit; checks appear once on a pull request.
- A branch without a pull request is not built. Open a (draft) pull request
  to get CI on it.
