# ADR-92wy: Local Bitbucket and TeamCity sandboxes for connector checks

- **Status:** Accepted
- **Date:** 2026-12-13
- **Requirements:** REQ-015, QUAL-010

## Context

ADR-jch7 gave the Jira connector a local server, and its tests now replay real responses. The
Bitbucket and TeamCity clients were still checked only against responses written from the vendors'
documentation (REQ-015), with several shapes marked UNVERIFIED. A customer's Bitbucket or TeamCity
is not for experiments either.

## Decision

Do for Bitbucket and TeamCity what ADR-jch7 does for Jira:

- `tools/bitbucket-sandbox/`: Bitbucket Data Center started with the Atlassian Plugin SDK (its test
  licence), pinned to 10.5.4 (the spec the notes follow), a Caddy file for HTTPS, `seed.mjs` for a
  project, a repository with the demo repository and a repository access token, and `record.mjs`
  that rebuilds `ACME/thermostat` and writes the responses the tests replay.
- `tools/teamcity-sandbox/`: TeamCity Professional (no licence key) 2026.2.3 and one build agent
  from the server, a Caddy file, and `record.mjs` that creates the AI run build configuration and
  records queued, running, finished, cancelled and paused builds and their artifacts. The server
  comes from download.jetbrains.com, or else from the official Docker image's layer read over
  Docker Hub's registry API, so that Docker itself is not needed. The first start's confirmation
  and licence agreement are done by a person in the browser.

Setup is in `docs/bitbucket-sandbox.md` and `docs/teamcity-sandbox.md`. The tools are not part of
the product and no test or CI job runs them.

## Alternatives

- **Docker Compose with the vendors' images.** Bitbucket's image needs a licence (a timebomb
  licence expires after 3 hours), and Docker is not on every developer machine; the TeamCity
  script can still take its files from the image.
- **Accepting TeamCity's licence agreement in the script.** The agreement binds whoever runs the
  server; a person accepts it.
- **Switching off HTTPS or the certificate check for the sandboxes.** Weakens QUAL-010, as in ADR-jch7.

## Consequences

- The Bitbucket recordings are real: the first run found that Bitbucket's raw pull request diff
  names files `src://…` and `dst://…`, not git's `a/…` and `b/…` (REQ-015 AC9), and settled the
  UNVERIFIED description limit (32768) and `createdDate` unit (epoch milliseconds).
- The TeamCity recordings are real too (2026.2.3): an unknown build configuration answers 404, a
  password parameter's value does not come back, a queued build is read through `builds/id:N`, and
  artifact listings carry no `fullName`. TeamCity refuses `file://` repositories, so the recorder
  serves its repository with `git daemon` on the loopback interface.
- Recording again can change values the tests assert (ids, times, commit ids), as with Jira.
- The SDK's and JetBrains' licence terms bind whoever runs them.
