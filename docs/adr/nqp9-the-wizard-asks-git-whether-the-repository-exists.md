# ADR-nqp9: The wizard asks git whether the repository exists

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-017, QUAL-001

## Context

The first-run wizard checked the repository address only for its form (ADR-0059). A typo such as
`https://github.com/kuenstl/thermostat-dem` got a check mark and "GitHub: kuenstl/thermostat-dem",
which reads as "found", and the mistake showed only once the factory ran in real mode. Whether a
repository exists can only be asked of its server, and the wizard has no token yet at step 1: the
tokens are stored a step later.

## Decision

The backend gets `setup reach`: it reads the address on standard input, derives the clone address
(GitHub `{git}/{owner}/{name}.git`, Bitbucket `{base}/scm/{project}/{name}.git`) and runs
`git ls-remote <clone address> HEAD` through `GitIsolation` (no global or system configuration, so
no credential helper; no terminal prompt) for at most 20 seconds. It answers `found`, `missing`
(git says the repository is not there, or that it needs a sign-in: without a token the two look
alike) or `unreachable` with git's last line. The app's `probe_repository` command runs it; the
wizard asks after each change of a well-formed address, a moment after typing stops, and drops an
answer for an earlier address.

The check mark means "a repository answered". A cross ("not found, or private") does not keep the
person from going on, because a private repository answers only with the token stored in the next
step; `setup check` and the factory's health page check the systems with the token.

## Alternatives

- **The GitHub or Bitbucket REST API.** Needs a token for private repositories too, and a client per
  system; git speaks to both the same way and is already required.
- **git with the user's own configuration and credential helper.** Would find private repositories,
  but runs helpers (Git Credential Manager can open a sign-in window) and reads configuration the
  factory never reads elsewhere (ADR-0018).
- **Block "Continue" until a repository answers.** Would stop every private repository.

## Consequences

A typo now shows as a cross before the person goes on. Each lookup starts the backend executable and
git, so the wizard waits for typing to stop. A private repository shows a cross with the reason, which
the person has to read; the factory's real check comes with the token.
