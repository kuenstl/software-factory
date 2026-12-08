# ADR-0028: The Svelte UI is served at the root and the Blazor pages are removed

- **Status:** Accepted
- **Date:** 2026-12-08
- **Requirements:** REQ-020, REQ-019, REQ-001, REQ-016, QUAL-011

## Context

ADR-0019 replaces the Blazor pages with the SvelteKit UI and removes them "once the Svelte UI
covers every page and the acceptance steps read the API instead of HTML". ADR-0022 served the
Svelte UI under `/ui/` until then. The Svelte UI now has every page, Playwright drives each of
them and a demo day against demo mode (ADR-0027), and the review board already does more than
its Blazor page (ADR-0026). Two UIs mean every change is made twice or one of them drifts, and
a desktop app (ADR-0020) can only bundle the Svelte one. This is phase 6 of
`docs/desktop-and-server.md`.

## Decision

- The Razor components (`Factory.Web/Components`), `AddRazorComponents`, the antiforgery
  middleware, static web assets and the Blazor error and not-found pages are removed. An
  unexpected error outside development is problem details (`AddProblemDetails`,
  `UseExceptionHandler`).
- The backend serves the built UI at `/` (`Hosting/WebUi.cs`): its files as static files
  without sign-in, and every other GET path without a file extension as `index.html`. That
  route is a catch-all, so `/api/**` (whose unknown paths stay 404), `/healthz` and the bundle
  links win. The build still goes to `wwwroot/ui` (`Factory:UiDirectory`).
- The SvelteKit base path is `''`. `PORTED_PAGES` and the fallback links to Blazor pages are
  gone; `pageHref` keeps its `base` parameter, so the UI still works under a base path.
- The stylesheet and fonts move from `wwwroot` to `ui/src/styles`; Vite bundles them. The UI
  owns the design system of `DESIGN.md`.
- Acceptance steps and web tests that read Blazor HTML read the API instead, as the UI does.
  The bUnit page tests and the package go (ADR-0025 is superseded); `Support/DemoHarness`
  keeps their seeding helpers for the service tests. The coverage thresholds stay at 94% line
  and 85% branch (QUAL-011); without the pages the suite measures 95.5% / 87.3%.
- A source check (`WebUi.feature`) fails when a `.razor` or `.cshtml` file returns under `src/`.

## Alternatives

- Keep the Blazor pages read-only as a fallback: two UIs to keep in step, with no user
  who needs the second one.
- Move the UI to `/` but keep a `/ui/` redirect: nobody has bookmarks of `/ui/` outside
  development, and a redirect is one more route to test.

## Consequences

- One UI. The .NET build and tests still never need Node; a page change is tested with Vitest
  and Playwright (`npm test`, `npm run e2e`), not in `dotnet test`.
- `dotnet run --project src/Factory.Web` alone shows the hint to build the UI until
  `npm run build` (or `-p:BuildUi=true`) has run once.
- Supersedes ADR-0022 (the `/ui/` base path and `PORTED_PAGES`) and ADR-0025 (bUnit page
  tests). The demo user's sign-in is unchanged: the UI's shell is public, its data is not.
