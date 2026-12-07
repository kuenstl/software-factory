# ADR-0019: A SvelteKit single-page UI over a JSON API replaces the Blazor Server UI

- **Status:** Accepted
- **Date:** 2026-12-07
- **Requirements:** REQ-019, REQ-017, REQ-018, QUAL-004, QUAL-009

## Context

The factory should run as a desktop app on a developer's PC (ADR-0020) and as a
team service on a Windows Server (ADR-0021). ADR-0006 chose Blazor interactive
server rendering: every page is a live circuit into the orchestrator process and
injects its services directly, so the UI cannot be shipped or hosted apart from
the backend, and a desktop shell can only point at a URL. The product owner asked
for "a real web UI" packaged with Tauri.

## Decision

- The backend exposes everything the pages show and do as JSON under `/api`
  (REQ-019). The API returns records (`Factory.Web/Api/ApiContracts.cs`), never EF
  entities. Enums are written by name.
- Every API endpoint needs a signed-in user. Writes need the `X-Factory-Request`
  header, which a cross-site form or link cannot send and which a cross-site script
  could send only after a CORS preflight that the API never allows.
- The new UI is a SvelteKit app with TypeScript in `ui/`, built with
  `adapter-static` as a single-page app. The backend serves the built files in
  server mode; the desktop app bundles them.
- Ticket text, PR comments, diffs and repository content are shown as text only;
  the UI never uses `{@html}` (QUAL-004).
- Node LTS and a committed lockfile build the UI; package versions are pinned as
  in `Directory.Packages.props`. UI tests use Vitest (components) and Playwright
  (end to end against demo mode). xUnit stays the only .NET test framework.
- Migration: the API lands first, next to the Blazor pages, which keep working.
  The Blazor pages are removed once the Svelte UI covers every page and the
  acceptance steps read the API instead of HTML.

This supersedes the UI part of ADR-0006 (Blazor interactive server). .NET 10,
pinned packages and warnings as errors stay.

## Alternatives

- Keep Blazor and wrap the local URL in Tauri: least work, but the UI stays a
  circuit into the backend and is not a separate web UI.
- Blazor WebAssembly: one language, but a large download and still a .NET-specific
  UI stack inside a web shell; the API split is needed anyway.
- React: larger ecosystem, more code for the same pages. Svelte was the product
  owner's choice.

## Consequences

- A second toolchain (Node) in the repository; `AGENTS.md` lists its commands.
- The API is a contract: the acceptance steps exercise it (`WebApi.feature`).
- Interactive updates (refinement chat, night progress) need polling or a
  SignalR hub; the hub follows with the Svelte pages that need it.
