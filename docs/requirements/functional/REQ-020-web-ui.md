## REQ-020: Web UI

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** The desktop app and a team server need a UI that is built and shipped apart from the backend and talks to it only through the JSON API (ADR-0019, ADR-0027, ADR-0028, REQ-019).
- **Gherkin:** `Acceptance/Features/WebUi.feature`
- **Tests:** `Web/WebUiTests`, `Web/LateDirectoryFileProviderTests`; Vitest in `ui/src/lib/*.test.ts` (AC8: `routes.test.ts`, AC9: `theme.test.ts`); Playwright in `ui/e2e/*.spec.ts` (AC7)
- **Implementation:** `ui/` (the only UI, ADR-0028), `Factory.Web/Hosting/WebUi.cs`, `Factory.Web/Hosting/LateDirectoryFileProvider.cs`, `Factory.Web.csproj` (`PublishWebUi`), `ui/src/lib/components/Breadcrumb.svelte` (AC8), `ui/src/lib/theme.ts`, `ui/src/app.html` and the sidebar of `ui/src/routes/+layout.svelte` (AC9)

### User story

As a developer, I want the factory's pages as a web UI over the API, so that the same UI runs in the desktop app, in a browser against a team server and in demo mode.

### Acceptance criteria

1. The UI is a SvelteKit single-page app in `ui/` and the factory's only UI; the backend has no pages of its own (ADR-0028). Its pages: the "Needs you" overview, the refinement list and chat, the run planner, the Implementation page (the latest runs, REQ-006), the review board, station times, metrics (REQ-035), health and settings, the audit log and getting started (REQ-036). It reads and writes only through `/api` (REQ-019).
2. Every write the UI sends carries the `X-Factory-Request` header; a refusal from the API (problem details) is shown with its reason, inside the UI's frame even when the user is not signed in or the backend cannot be reached. A write the API answers with 204 No Content counts as done.
3. Ticket text, PR comments, diffs and repository content are shown as text only: no file under `ui/src` uses `{@html}` (QUAL-004).
4. The backend serves the built UI at `/`. A path without a file extension answers with the UI's `index.html`, so a deep link opens the right page; a missing file is 404, and so is an unknown path under `/api`. The data still needs a signed-in user (REQ-019 AC2). A UI built while the backend runs is served without a restart, and `dotnet publish -p:BuildUi=true` ships it.
5. Every link of the UI stays inside the UI.
6. The UI uses the design system of `DESIGN.md`: `ui/src/styles/app.css`, its tokens and fonts, bundled into the build.
7. Every page works in a browser against the backend in demo mode, tested with Playwright (`npm run e2e`, ADR-0027): each page opens from the navigation without an error in the browser, every page under `ui/src/routes` is also opened directly by a spec (`page.goto('/…')`), and a demo day goes through refinement, the run planner, the Implementation page, the metrics and the review board. The backend serves the UI's files from its folder with their content type, also to a browser that accepts gzip.
8. Every page below a list page (a ticket's refinement, a new feature, a ticket's plan, a run) shows a breadcrumb above its title: a link back to its list, named as the navigation names it ("Refine", "Plan", "Implementation"), then the page itself ("ACME-101", "New feature", "Run 12"). The way back never needs the navigation.
9. The sidebar's footer has a quiet theme button (an icon only, named for screen readers) that goes through three themes: "System" (the default; follows the operating system's light or dark setting), "Light" and "Dark". Its icon shows the current theme and its name says which comes next. The choice applies at once on every page, is kept in the browser (`localStorage`) and is applied before the first paint when a page opens, so the other theme never flashes. Both themes use the role tokens of `DESIGN.md`.

### Out of scope

- Live updates: following the event stream is REQ-030.

### Open questions

- None.
