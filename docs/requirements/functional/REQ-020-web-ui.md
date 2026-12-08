## REQ-020: Web UI

- **Status:** Accepted
- **Milestone:** 10
- **Rationale:** The desktop app and a team server need a UI that is built and shipped apart from the backend and talks to it only through the JSON API (ADR-0019, ADR-0022, ADR-0027, REQ-019).

### User story

As a developer, I want the factory's pages as a web UI over the API, so that the same UI runs in the desktop app, in a browser against a team server and in demo mode.

### Acceptance criteria

1. The UI is a SvelteKit single-page app in `ui/` with the pages of the Blazor UI: the "Needs you" overview, the refinement list and chat, the run planner, the morning report, the review board, health and settings, and the audit log. It reads and writes only through `/api` (REQ-019).
2. Every write the UI sends carries the `X-Factory-Request` header; a refusal from the API (problem details) is shown with its reason, inside the UI's frame even when the user is not signed in or the backend cannot be reached. A write the API answers with 204 No Content counts as done.
3. Ticket text, PR comments, diffs and repository content are shown as text only: no file under `ui/src` uses `{@html}` (QUAL-004).
4. The backend serves the built UI under `/ui/`. A path under `/ui/` without a file extension answers with the UI's `index.html`, so a deep link opens the right page; a missing file under `/ui/` is 404. The data still needs a signed-in user (REQ-019 AC2). A UI built while the backend runs is served without a restart, and `dotnet publish -p:BuildUi=true` ships it.
5. While the migration runs (ADR-0019), a page the UI does not have yet links to the Blazor page at the same route outside `/ui/`.
6. The UI uses the design system of `DESIGN.md`: the backend's `wwwroot/app.css`, its tokens and fonts.
7. Every page works in a browser against the backend in demo mode, tested with Playwright (`npm run e2e`, ADR-0027): each page opens from the navigation without an error in the browser, every page the UI links inside itself is also opened directly by a spec (`page.goto('/ui/…')`), and a demo day goes through refinement, the run planner, the morning report and the review board. The backend serves the UI's files from its folder with their content type, also to a browser that accepts gzip.

### Out of scope

- Live updates: the UI reloads after a write until the SignalR hub exists (REQ-019).
- Serving the UI at `/`: that happens when the Blazor pages are removed (`docs/desktop-and-server.md`, phase 6).

### Open questions

- None.
