# ADR-0033: Real mode runs on the desktop backend with the protected store and the Copilot agent

- **Status:** Accepted
- **Date:** 2026-12-09
- **Requirements:** REQ-031, REQ-015, REQ-017, QUAL-005

## Context

`Factory:Mode=Production` stopped every start (ADR-0003) until Windows authentication
and the production secret providers existed. Since then the real connectors (REQ-015),
the Bitbucket source mirror (REQ-021), the desktop hosting with its per-start token and
the protected secret store (ADR-0030) have all been built. Windows authentication is
still missing. It is part of server hosting (REQ-018), which is not built yet.

Real mode puts the orchestrator's Jira, Bitbucket and TeamCity tokens behind the API. So
the question is which setups may start in real mode, and what happens when Jira does not
answer at start.

## Decision

- `Factory:Mode=Production` calls `AddFactoryProduction`. That wires `AddFactoryConnectors`
  and the secret store as the `ISecretProvider`, with no demo wrapper and no stand-in
  Copilot token. The Copilot agent, executor and reviewer come from `AddFactoryCore` as
  in demo mode. No fake, no canned agent and no demo sign-in is registered. This
  supersedes ADR-0003's "`Production` mode fails at startup".
- `RealMode.EnsureCanStart` stops the start, naming every problem at once, when:
  - **the hosting is `Laptop`.** It signs in every request from this machine as the
    demo user, which would hand the real tokens to any local process. `Desktop` signs in
    only with the per-start token. `Server` follows with REQ-018.
  - **the secrets come from the environment.** `FACTORY_SECRET_*` is for development,
    and only the protected store keeps a token out of every child process's reach
    (QUAL-005, RISK-007).
  - **the Copilot SDK executor is off.** The refinement chat and the review need its
    agent. The demo agents' canned answers would look real.
  - **the TeamCityExecutor is on behind a desktop backend.** TeamCity agents cannot
    reach a loopback backend for their bundle (ADR-0030).
- A Jira problem at start does not stop the start. `TicketSync.TrySyncAsync` keeps the
  last snapshots and records the error, and the health page shows the last sync: its
  count or its error. It catches:
  - connector errors, including a 200 whose body is not JSON, which `RestCalls` now
    reports as a connector error;
  - HTTP errors, a 404 (`KeyNotFoundException`) and HttpClient's timeout;
  - a token that is missing or cannot be decrypted (`SecretUnreadableException`).

  Any other error is a bug and still stops the start.
- The sync at start may take at most `Factory:StartupSyncTimeout` (10 s), because the
  backend only listens after it. A bounded wait keeps demo mode and the tests
  deterministic: their tickets are there when the first page loads. A sync in the
  background after the host has started would open the app at once, but every caller
  would then have to handle tickets that are not there yet.

## Alternatives

- **Keep refusing real mode until server hosting is built.** That would delay real use
  for teams that run the factory on a developer PC, which is the main case (REQ-017).
- **Allow `Laptop` hosting with a warning.** Every local process, and every web page
  through DNS rebinding, could drive the real systems as the demo user.
- **Fall back to the demo agents without Copilot.** Canned refinement proposals and
  review findings on real tickets would mislead the team.
- **Stop the start when Jira does not answer.** A desktop backend starts at logon,
  often before the VPN is up. The app should open and say what is wrong.

## Consequences

- Real mode can be used today on a developer PC. The Copilot agent runs the night,
  refinement and review, and the TeamCityExecutor waits for server hosting.
- Tickets are synced only at start. A sync while the backend runs is still to do
  (REQ-031, out of scope).
- Verification still uses the demo step bindings. A customer repository needs its own
  bindings before its hidden scenarios can pass (REQ-013, open question).
