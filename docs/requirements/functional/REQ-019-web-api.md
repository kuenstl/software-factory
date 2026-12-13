## REQ-019: Web API

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** The web UI, the desktop app and a team server share one backend; the UI talks to it only through a JSON API (ADR-0019).
- **Gherkin:** `Acceptance/Features/WebApi.feature`
- **Tests:** `Web/WebApiTests`, `Web/WebApiNightTests`
- **Implementation:** `Factory.Web/Api/*`, `Factory.Web/Hosting/TicketQueries.cs`, `Factory.Web/Hosting/RunQueries.cs`

### User story

As a developer of the factory's UI, I want everything the pages show and do available as JSON, so that the UI can be built, shipped and hosted apart from the orchestrator.

### Acceptance criteria

1. Under `/api` the backend offers, as JSON: the signed-in user and mode (`/me`); the overview with its items, stage counts and tickets (`/overview`); the refinement list, one refinement with its ticket, and starting, answering, restarting, discarding, editing and approving a refinement (`/refinements`); the run planner and planning runs (`/runs`); the latest runs (`GET /runs`, older ones with `?from=<run id>`, REQ-006); the metrics (`/metrics`, REQ-035); the review board, reviewing a pull request, deciding on a finding, posting accepted findings and starting a review fix (`/review`, REQ-nj7d); health and settings (`/health`); and the audit log (`/audit`, older entries with `?from=<entry id>`, REQ-009).
2. Every API request needs a signed-in user; demo mode signs in only requests from this machine (REQ-001 AC3).
3. A request that writes (any method other than GET and HEAD) without the `X-Factory-Request` header is refused with 400 and changes nothing.
4. Refusals are problem details: an unknown ticket, refinement or pull request is 404; an action the state does not allow is 409 with the reason; a failing Jira, Bitbucket or TeamCity call is 502.
5. Enums are written by name, and the API returns no stored entity as is: only the fields the UI needs.
6. Writes go through the same services as the pages, so the OutboundWriter and the audit log apply unchanged (QUAL-006), and the actor is the signed-in user.
7. An unknown path under `/api` is 404.

### Out of scope

- Live updates: the event stream `/api/events` is REQ-030.
- Public API clients and versioning: the API serves the factory's own UI.

### Open questions

- None.
