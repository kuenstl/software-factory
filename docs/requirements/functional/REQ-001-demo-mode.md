## REQ-001: Demo mode

- **Status:** Implemented
- **Milestone:** 1
- **Rationale:** Everything must run without customer systems, so the workshop and development work on a laptop.
- **Gherkin:** `Acceptance/Features/DemoMode.feature`, `Acceptance/Features/FirstRunSetup.feature` (AC7, AC8)
- **Tests:** `Web/DemoModeTests` (sign-in from this machine only, AC7 database folder), `Web/LegacyDemoDatabaseTests` (AC8), `Executors/FakeExecutorTests`, `Connectors/Contracts/InMemoryContractTests`
- **Implementation:** `Factory.Web/Hosting/*` (`DemoAuthenticationHandler`; AC7 `FactoryServiceCollectionExtensions.WorkDirectory`; AC8 `LegacyDemoDatabase`, `FactoryStartup`), `Factory.Connectors/Fakes/*`, `Factory.Executors/Fake/FakeExecutor.cs`, `samples/demo-repo`

### User story

As a workshop participant, I want to run the whole factory on my laptop with `dotnet run`, so that I can learn and extend it without Jira, Bitbucket, TeamCity or a Copilot login.

### Acceptance criteria

1. With `Factory:Mode = Demo` (the default), `dotnet run --project src/Factory.Web` starts the factory and serves its UI (REQ-020, built once with `npm run build` in `ui/`) without any external system, token or login.
2. In demo mode Jira, Bitbucket and TeamCity are in-memory fakes seeded with demo data (Jira project `ACME`, repository `ACME/thermostat` = `samples/demo-repo`). At startup the tickets of the demo's Jira project are synced into the factory database and listed on the overview page. Demo mode always uses these systems, the project `ACME` and the repository `ACME/thermostat`, whatever tracker, project and repository real mode's settings name (fix, 2026-12-12): those settings stay shared (AC7), and the ticket sync would otherwise remove the demo's tickets as no longer listed (REQ-039 AC12).
3. In demo mode a fixed dev user (`Factory:DemoUser`, default `demo.developer`) is signed in and shown in the header, together with a "Demo mode" badge. Only requests from this machine (loopback) are signed in; a request for data (`/api`) from another machine gets 401, because demo mode can run real agents (ADR-0018). For the same reason the backend answers only requests whose `Host` is `localhost`, `127.0.0.1` or `[::1]`, as the desktop backend does for its two names (ADR-0030): a page of another site whose name was pointed at this machine (DNS rebinding) gets 400. Whoever reaches the demo under another name (a forwarded port of a dev container, a tunnel) names it in ASP.NET Core's `AllowedHosts` setting (`AllowedHosts=name.example;localhost`); `*`, the shipped value, means the loopback names here.
4. In demo mode the executors are the FakeExecutor and the BuildAgentExecutor against the fake TeamCity, whose simulated agent returns the FakeExecutor's result (REQ-014; changed in milestone 8, before that the FakeExecutor was the only one). For a demo ticket with a canned patch it returns that patch and a run report; the patch applies to `samples/demo-repo`. For any other ticket it ends `Blocked` with an open question in the report.
5. The UI shell links the pages of features 1–8: refinement, run planner, Implementation (the latest runs), review board, metrics, health and settings, audit log. The navigation's stages come from the overview's data (`/api/overview`); the links are tested in the browser (REQ-020 AC7).
6. The ticket sync at startup is recorded in the audit log as `tickets.sync` by `factory`.
7. Demo mode keeps its database and its context bundles in `<DataDirectory>/demo`, apart from real mode's `<DataDirectory>/factory.db` (ADR-0064). A backend that switches from demo to real mode (REQ-017 AC5.4) shows none of the demo tickets, runs or audit entries, and one that switches back shows the demo as it was. Tokens, settings and the source mirror stay shared.
8. Real mode starts without the demo's data of a data folder from before AC7 (ADR-0072): when `<DataDirectory>/factory.db` holds every demo ticket with the demo's summary, it is moved with its context bundles into `<DataDirectory>/demo` before real mode opens it, and real mode's audit log records `demo.data.moved` with where it went. Nothing is deleted.

### Out of scope

- Real connectors (REQ-015) and real mode (REQ-031).
- Seeding runs, refinements or findings into the database; later milestones add demo flows through the use cases.

### Open questions

- None.
