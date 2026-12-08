# ADR-0027: Playwright end-to-end tests of the Svelte UI against demo mode

- **Status:** Accepted
- **Date:** 2026-12-07
- **Requirements:** REQ-020, QUAL-003

## Context

The Svelte UI (ADR-0019, ADR-0022) had Vitest tests of its modules, and the .NET
tests checked that the backend serves a stand-in `index.html`. Nothing opened the
real build in a browser against the real backend. Phase 6 of
`docs/desktop-and-server.md` removes the Blazor pages only once Playwright covers
every page.

The first Playwright run found that no page worked when the backend was started
after `npm run build`: the build had put `wwwroot/ui` into the backend's static web
assets, so `MapStaticAssets` answered `/ui/_app/*` before `Hosting/WebUi.cs`, and
its gzip variants came back empty with no content type. Chromium refuses a module
script without a JavaScript type. The manifest is also taken at build time, so it
goes stale when the UI is rebuilt while the backend runs.

ADR-0025 turned Playwright down for the Blazor pages' handlers; that still holds.
Here the question is whether the shipped UI works in a browser against the backend.

## Decision

- `@playwright/test` in `ui/` (`npm run e2e`): `vite build`, then Playwright starts
  the backend with `dotnet run` in demo mode on port 5199 with a fresh data folder
  and drives Chromium through `/ui/` (`ui/playwright.config.ts`, `ui/e2e/`).
- `e2e/pages.spec.ts` opens every page from the navigation, a deep link, the
  overview link to a refinement and a refusal shown in the frame.
  `e2e/demo-day.spec.ts` goes through a demo day in order: refine and approve
  ACME-101, a refused example on ACME-102, an A/B pair started now, the morning
  report once both runs finished, accept, dismiss and post findings on the review
  board, the audit log.
- A test fails on any script error or console error in the browser
  (`e2e/fixtures.ts`), except a 4xx the page shows as a refusal.
- One worker, one backend: the demo day changes the data. Specs do not depend on
  their order; a spec that reads only uses tickets the demo day leaves alone.
- CI runs a second job, `ui`: `npm ci`, `npm run check`, `npm test`, Chromium, and
  `npm run e2e`; the Playwright report is uploaded when it fails. `dotnet test`
  stays free of Node and browsers.
- `wwwroot/ui` is not a static web asset (`<Content Remove="wwwroot/ui/**" />`);
  `WebUi.cs` alone serves it, and the `PublishWebUi` target copies it into the
  publish output. `WebUi.feature` checks both lines of the project file and that a
  script is served as JavaScript to a browser that accepts gzip.

## Alternatives

- **Playwright in the .NET test project** (Microsoft.Playwright): one test command,
  but every `dotnet test` would need Node for the build and a browser, against
  ADR-0022's "the .NET build and tests never need Node".
- **Hosting the backend in-process with `WebApplicationFactory`:** the test server
  has no real socket for a browser; Kestrel would have to be wired by hand.
- **Reusing a running backend:** faster locally, but its data is not the demo data
  any more, and the demo day expects ACME-101 unrefined.

## Consequences

- The UI is tested the way it ships: the built files, served by the backend, in a
  browser. A broken content type, base path or API call fails CI.
- `npm run e2e` takes about a minute, most of it waiting for the scheduler to start
  the runs planned for now.
- Phase 6 can remove a Blazor page once its Svelte page is covered here.
