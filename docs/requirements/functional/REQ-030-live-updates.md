## REQ-030: Live updates

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** A refinement, a night run or a review changes while a page is open: the night runner works in the background, and on a team server several people use one factory. A page should show the change without a reload (ADR-0019, ADR-0032).
- **Gherkin:** `Acceptance/Features/LiveUpdates.feature`
- **Tests:** `Web/ChangeFeedTests`, `Web/ChangeFeedInterceptorTests`, `Web/EventStreamTests`, `Web/RunProgressTests`; Vitest `ui/src/lib/live.test.ts`; Playwright `ui/e2e/live.spec.ts`
- **Implementation:** `Factory.Web/Hosting/ChangeFeed.cs`, `Factory.Web/Hosting/ChangeFeedInterceptor.cs`, `Factory.Web/Api/EventEndpoints.cs`, `ui/src/lib/live.ts`, `ui/src/routes/+layout.svelte`, the `depends` of every `+page.ts`

### User story

As a developer, I want every open page to show what changed in the factory as it happens, so that I see night progress, other people's refinements and new review findings without reloading.

### Acceptance criteria

1. `GET /api/events` is a stream of Server-Sent Events for the signed-in user (REQ-019 AC2). It opens with a `ready` event, then sends a `changed` event whose data is an area when something in that area was saved: `tickets`, `refinements`, `plans` (REQ-034), `runs`, `reviews` or `audit`; `progress` when a running run's progress changed (REQ-006 AC11), at most once a second for its trajectory. It carries no ticket, refinement or run data; the page reads that through the API as before.
2. Every save to the factory database announces its areas, whichever service or background job saved it, so a run the night runner finishes is announced like a write of the UI. A save that fails announces nothing.
3. Changes that arrive faster than a client reads them are merged: each area is sent at most once until the client has read it.
4. The stream ends when the client goes away or the backend stops; it never keeps the backend from shutting down. While nothing changes it sends a `ping` event every 15 seconds, so proxies keep it open and the UI can tell a quiet stream from a dead one.
5. The UI follows the stream in every page's frame with the same sign-in as its other requests (the desktop token in the `Authorization` header, never in the address). On a `changed` event it reads again only the data that depends on that area: the navigation counts and the open page. Every `ready` reads everything again, because what changed before the stream opened (while the page loaded, or while the stream was broken) is unknown. When the stream breaks, or says nothing for 45 seconds, the UI connects again with a growing delay.
6. A live update keeps what the user is typing: the refinement chat replaces its answer and draft only when the refinement itself changed, and an example the agent refuses stays as typed even when the refusal's own update arrives before the reply.

### Out of scope

- Pushing the data itself (diffs of pages), and per-user filtering: every signed-in user sees every area.
- The agent's output on the stream itself: a running run's page reads it through the API on `progress` (REQ-006 AC11).

### Open questions

- None.
