# Desktop app, simple setup and Windows Server hosting

What it takes to install the factory on a developer PC with one installer, give it
a real web UI in a Tauri desktop app with the C# backend doing the agentic work in
the background, and keep hosting the same thing on a Windows Server. Decisions:
[ADR-0019](adr/0019-spa-ui-over-a-json-api.md),
[ADR-0020](adr/0020-desktop-app-with-tauri-and-a-backend-sidecar.md),
[ADR-0021](adr/0021-hosting-on-windows-server.md),
[ADR-0022](adr/0022-svelte-ui-under-ui-during-the-migration.md). Requirements:
[REQ-017](requirements/functional/REQ-017-desktop-app-and-installer.md),
[REQ-018](requirements/functional/REQ-018-server-hosting.md),
[REQ-019](requirements/functional/REQ-019-web-api.md),
[REQ-020](requirements/functional/REQ-020-web-ui.md).

## Target picture

```
 Dev PC (per user)                          Windows Server (team)
 ┌──────────────────────────────┐           ┌──────────────────────────────────┐
 │ Tauri app (desktop/)         │           │ Windows Service (gMSA)           │
 │  webview: Svelte UI (ui/)    │──or URL──▶│  Factory backend, HTTPS          │
 │        │ token + /api        │           │  Windows auth + AD group         │
 │        ▼                     │           │  serves Svelte UI + /api         │
 │ backend sidecar (Factory.Web)│           └──────────────────────────────────┘
 │  127.0.0.1:<port>, per user  │                  ▲ browser (team)
 │  night scheduler, executors  │
 └──────────────────────────────┘
```

One backend (`src/Factory.Web`), two hostings (`Factory:Hosting=Desktop|Server`),
one UI (`ui/`), orthogonal to `Factory:Mode=Demo|…`.

## Gap analysis

| Area | Before | Needed |
| --- | --- | --- |
| Decisions | ADR-0006 Blazor Server; brief: laptop only, no login | ADR-0019..0021 (done) |
| Backend API | none: pages inject services and the database | JSON API under `/api` (done, REQ-019); SignalR hub for live updates |
| UI | Blazor pages with logic inline | SvelteKit SPA in `ui/` (every page under `/ui/`; Blazor still at `/`) |
| Hosting | Kestrel on localhost, demo sign-in | Desktop: loopback, per-start token, Host check, CORS for Tauri only. Server: Windows Service, HTTPS, Negotiate + AD group |
| Real mode | `Factory:Mode` other than Demo throws (milestone 9) | DPAPI secrets providers, real connectors wired; needed for any real install |
| Packaging | `dotnet run` | self-contained single-file backend, Tauri app with sidecar, NSIS installer; server install script |
| Tests | acceptance steps read HTML | steps read the API (started: `WebApi.feature`); Vitest and Playwright for `ui/` (both running) |

## Phases

1. **API next to Blazor (done).** `Factory.Web/Api/*`: one file per area, records in
   `ApiContracts.cs`, sign-in on every endpoint, `X-Factory-Request` on writes,
   problem details for refusals. Pages and API share `TicketQueries` and
   `RunQueries`. Next: a SignalR hub for the refinement chat and night progress;
   OpenAPI document and generated TypeScript types.
2. **Svelte UI (started, REQ-020).** `ui/` with SvelteKit 3, TypeScript and
   `adapter-static` (SPA fallback). Routes as today: `/`, `/refinement`,
   `/refinement/[key]`, `/runs`, `/review`, `/morning-report/[date]`, `/audit`,
   `/health`. The layout imports `wwwroot/app.css` (tokens, fonts, `DESIGN.md`). Text
   from tickets, PRs and diffs as text only. `npm run build` writes into
   `wwwroot/ui`; `dotnet build -p:BuildUi=true` runs it first. The backend serves it
   under `/ui/` (`Hosting/WebUi.cs`) next to the Blazor pages; links to a page the
   UI does not have yet go to the Blazor page (`ui/src/lib/routes.ts`).
   Done: layout and navigation, overview, refinement list and chat, run planner,
   morning report, review board, health, audit log. A scenario in `WebUi.feature`
   fails when a Blazor page has no Svelte page or is missing from `PORTED_PAGES`.
   The review board has a review-first diff view the Blazor page lacks (REQ-026, ADR-0026).
   Playwright drives the built UI in Chromium against the backend in demo mode
   (`npm run e2e`, `ui/e2e/`, ADR-0027): every page, and a demo day from refinement
   to posted review findings; CI runs it in the `ui` job.
3. **Hostings.** Desktop and Server as in ADR-0020 and ADR-0021, plus the
   milestone 9 secrets providers and real mode.
4. **Tauri app.** `desktop/src-tauri`: sidecar from
   `dotnet publish src/Factory.Web -c Release -r <rid> --self-contained -p:PublishSingleFile=true`,
   renamed `factory-backend-<target-triple>`; start it detached when `/healthz` does
   not answer; tray; "connect to a server". Verify Tauri 2 APIs first (rule 2).
5. **Setup.** NSIS per-user installer built by `build/build-desktop.ps1` (and `.sh`);
   first-run wizard (git, mode, tokens, night window, logon task via `schtasks`);
   `deploy/windows-server/install.ps1` and `uninstall.ps1`; `docs/setup-dev-pc.md`
   and `docs/setup-windows-server.md`.
6. **Remove Blazor** once the Svelte UI and Playwright cover every page.

## Prerequisites on a dev PC, by role

| Role | Needs |
| --- | --- |
| User of the desktop app | git; WebView2 (part of Windows 11) |
| Contributor | .NET 10 SDK, Node LTS, git; Rust and the Tauri prerequisites only to build the desktop app |
| Server admin | Windows Server 2022+, a gMSA, a TLS certificate, an AD group |

## Risks

- The local API is reachable by every process of the same user (token file) and,
  without the Host check and token, by web pages through DNS rebinding: ADR-0020.
- On a server, agent code runs as the service account: RISK-001 and RISK-004 weigh
  more, because several users' data and tokens are on one machine.
