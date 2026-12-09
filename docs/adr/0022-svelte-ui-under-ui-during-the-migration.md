# ADR-0022: The Svelte UI is served under /ui/ while the Blazor pages remain

- **Status:** Superseded by ADR-0028
- **Date:** 2026-12-07
- **Requirements:** REQ-020, REQ-019, QUAL-004

## Context

ADR-0019 replaces the Blazor pages with a SvelteKit single-page app, page by page.
Both UIs want the same routes (`/`, `/health`, `/morning-report/…`). The Blazor router
answers every path the API and static files do not, so the two cannot share the root
until the last Blazor page is gone. The installed SvelteKit is 3.5: its configuration
lives in `vite.config.ts` (a `svelte.config.js` is refused), `$app/paths` has no
`base` any more and `$lib` was replaced by Node subpath imports (`#lib`).

## Decision

- The SvelteKit app is built with `paths.base = '/ui'` and `adapter-static` with the
  fallback `index.html`, straight into `src/Factory.Web/wwwroot/ui` (git-ignored).
- The backend serves that folder under `/ui/` (`Hosting/WebUi.cs`): files as static
  files without sign-in, and every path without a file extension as `index.html`.
  The folder is `Factory:UiDirectory`, so tests use a stand-in `index.html` and the
  .NET build and tests never need Node. `-p:BuildUi=true` builds the UI first.
- A link to a page the Svelte UI does not have yet goes to the Blazor page at the
  same route (`ui/src/lib/routes.ts`); a ported page is added to `PORTED_PAGES`.
- The UI imports its modules as `#lib/…` (`package.json` `imports`) and reads the
  base path from `resolve('/')` (`#lib/paths.ts`).
- A source check in the tests (`Support/UiSource.cs`) fails when a file under
  `ui/src` renders a string as HTML (`{@html}`, `innerHTML`).

## Alternatives

- Serve the Svelte UI at `/` and move the Blazor pages under a prefix: every Blazor
  link, the acceptance steps that read its HTML and the bundle links would change
  twice.
- Only the Vite dev server with a proxy: nothing to ship or test against the backend
  until the end of the migration.
- Keep `$lib` through `alias`: works, but against the direction of the framework.

## Consequences

- Phase 6 of `docs/desktop-and-server.md` sets the base back to `''`, serves the UI
  at `/` and deletes `PORTED_PAGES`.
- While both exist, the navigation jumps between `/ui/…` and Blazor pages; the look
  is the same because both use `wwwroot/app.css`.
