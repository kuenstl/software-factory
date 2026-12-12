# 9. Architecture decisions

Significant decisions are recorded as ADRs in [docs/adr/](../../adr/)
(ADR-0001). Their number, title, status and date are in the files themselves; the
log below is generated from them (ADR-0061, ADR-0071).

## When to write an ADR

- A dependency or layering rule changes (§5).
- A framework, platform or major library is introduced, replaced or removed.
- A trust-boundary rule or an outbound write path changes (§3, QUAL-001, QUAL-006).
- A decision is expensive to reverse, or you were unsure and took the simpler option (AGENTS.md rule 9).

## Decision log

<!-- BEGIN generated: adrLog (node tools/docs/docs.mjs generate) -->
| ADR | Title | Status | Date |
| --- | --- | --- | --- |
| [ADR-0001](../../adr/0001-record-architecture-decisions.md) | Record architecture decisions | Accepted | 2026-11-19 |
| [ADR-0002](../../adr/0002-solution-layout.md) | Solution layout and dependency direction | Accepted | 2026-11-19 |
| [ADR-0003](../../adr/0003-demo-mode-with-fakes.md) | Demo mode with in-memory fakes and a FakeExecutor | Accepted; "`Production` mode fails at startup" is superseded by ADR-0033 | 2026-11-19 |
| [ADR-0004](../../adr/0004-ef-core-with-sqlite.md) | EF Core with SQLite | Accepted | 2026-11-19 |
| [ADR-0005](../../adr/0005-testing-stack.md) | xUnit and Reqnroll in one test project; documentation checks as tests | Accepted | 2026-11-19 |
| [ADR-0006](../../adr/0006-dotnet-10-blazor-server.md) | .NET 10 LTS, Blazor interactive server, pinned packages | Accepted; the Blazor UI is superseded by ADR-0019 | 2026-11-19 |
| [ADR-0007](../../adr/0007-connectors-rest-git-and-recordings.md) | Connectors over plain HttpClient, pushes with git, recordings from vendor docs | Accepted | 2026-11-19 |
| [ADR-0008](../../adr/0008-factory-configuration-and-bundles.md) | Factory configuration in YAML and Markdown, bundles as validated folder plus zip | Accepted | 2026-11-20 |
| [ADR-0009](../../adr/0009-ui-in-the-company-brand.md) | The UI follows the Künstl brand, with self-hosted fonts and a "Needs you" overview | Superseded by ADR-0011 | 2026-11-20 |
| [ADR-0010](../../adr/0010-copilot-sdk-executor.md) | Copilot SDK executor with a local source repository and a policy in code | Accepted | 2026-11-20 |
| [ADR-0011](../../adr/0011-clean-light-ui-with-green-accents.md) | A clean, light UI with green accents replaces the print-style brand look | Accepted; mark superseded by ADR-0041 | 2026-11-20 |
| [ADR-0012](../../adr/0012-refinement-chat.md) | Refinement as a pure state machine, agents behind a port, one outbound writer | Accepted; the plan step superseded by ADR-0048 | 2026-11-21 |
| [ADR-0013](../../adr/0013-night-pipeline-in-the-orchestrator.md) | The night runs in the orchestrator: in-process scheduler, guard before verification, verification on a clean clone | Accepted; the morning report superseded by ADR-0043 | 2026-11-21 |
| [ADR-0014](../../adr/0014-risk-based-review.md) | Risk-based review per hunk: zone first, two fresh reviewer passes, posting only on request | Accepted; "the zone always wins" is superseded by ADR-0018 | 2026-11-22 |
| [ADR-0015](../../adr/0015-teamcity-executor.md) | TeamCity executor: one-time bundle link, Copilot CLI on the agent, results as artifacts | Accepted; the link lifetime is superseded by ADR-0016 | 2026-11-23 |
| [ADR-0016](../../adr/0016-hardening-the-teamcity-agent-run.md) | Hardening the TeamCity agent run: the agent is treated as hostile after it starts | Accepted; when the token is removed is superseded by ADR-0018 | 2026-11-23 |
| [ADR-0017](../../adr/0017-untrusted-code-outside-the-tool-policy.md) | Code the agent wrote runs outside the tool policy | Accepted | 2026-11-25 |
| [ADR-0018](../../adr/0018-agent-code-shares-the-orchestrators-account.md) | Agent code shares the orchestrator's account: isolated git, guarded outbound writes, a verified base | Accepted | 2026-11-25 |
| [ADR-0019](../../adr/0019-spa-ui-over-a-json-api.md) | A SvelteKit single-page UI over a JSON API replaces the Blazor Server UI | Accepted | 2026-12-07 |
| [ADR-0020](../../adr/0020-desktop-app-with-tauri-and-a-backend-sidecar.md) | Desktop app with Tauri and the backend as a per-user sidecar | Accepted; CORS for the Tauri origins is superseded by ADR-0030 | 2026-12-07 |
| [ADR-0021](../../adr/0021-hosting-on-windows-server.md) | The same backend runs on a Windows Server as a service for the team | Accepted | 2026-12-07 |
| [ADR-0022](../../adr/0022-svelte-ui-under-ui-during-the-migration.md) | The Svelte UI is served under /ui/ while the Blazor pages remain | Superseded by ADR-0028 | 2026-12-07 |
| [ADR-0023](../../adr/0023-workshop-2026-agenda-additions.md) | Additions for the 2026 workshop agenda | Accepted; the morning report superseded by ADR-0043 | 2026-11-25 |
| [ADR-0024](../../adr/0024-arc42-coverage-gate-and-ci.md) | arc42 documentation, a ratcheting coverage gate and CI | Accepted; coverlet.msbuild is superseded by ADR-0029, the CI triggers by ADR-0042 | 2026-11-24 |
| [ADR-0025](../../adr/0025-component-tests-for-blazor-pages.md) | Component tests for the Blazor pages with bUnit | Superseded by ADR-0028 | 2026-11-24 |
| [ADR-0026](../../adr/0026-review-first-diff-view.md) | A review-first diff view with findings at their lines | Accepted; per-hunk marks and `j`/`k`, `r` superseded by ADR-0047 | 2026-12-07 |
| [ADR-0027](../../adr/0027-playwright-end-to-end-tests-of-the-ui.md) | Playwright end-to-end tests of the Svelte UI against demo mode | Accepted | 2026-12-07 |
| [ADR-0028](../../adr/0028-svelte-ui-at-the-root-without-blazor.md) | The Svelte UI is served at the root and the Blazor pages are removed | Accepted | 2026-12-08 |
| [ADR-0029](../../adr/0029-coverage-with-the-coverlet-collector.md) | Coverage is measured with coverlet's VSTest collector | Accepted | 2026-12-08 |
| [ADR-0030](../../adr/0030-desktop-hosting-and-the-protected-secret-store.md) | Desktop hosting serves the UI itself, and tokens are kept with Data Protection | Accepted | 2026-12-08 |
| [ADR-0031](../../adr/0031-bug-fixing-triage-model-routing-and-retrospectives.md) | Bug-fix runs with fail-to-pass verification, triage, a model per run type and factory retrospectives | Accepted; the morning report superseded by ADR-0043 | 2026-12-08 |
| [ADR-0032](../../adr/0032-live-updates-over-server-sent-events.md) | Live updates are Server-Sent Events that name the changed areas | Accepted | 2026-12-09 |
| [ADR-0033](../../adr/0033-real-mode-on-the-desktop-backend.md) | Real mode runs on the desktop backend with the protected store and the Copilot agent | Accepted | 2026-12-09 |
| [ADR-0034](../../adr/0034-source-control-system-chosen-in-the-orchestrator-settings.md) | The source control system is chosen in the orchestrator's settings | Accepted; naming superseded by ADR-0035 | 2026-12-09 |
| [ADR-0035](../../adr/0035-neutral-names-and-github-actions-build-server.md) | Vendor-neutral names, and GitHub Actions as a build server | Accepted | 2026-12-09 |
| [ADR-0036](../../adr/0036-open-source-under-the-mit-license.md) | Open source under the MIT License | Accepted | 2026-12-09 |
| [ADR-0037](../../adr/0037-server-hosting-details.md) | Server hosting signs in with Negotiate and an AD role, on one HTTPS endpoint | Accepted | 2026-12-09 |
| [ADR-0038](../../adr/0038-desktop-app-starts-the-backend-detached.md) | The desktop app starts the backend detached and shows it in a plain webview | Accepted; closing the window and "Quit" superseded by ADR-0065 | 2026-12-09 |
| [ADR-0039](../../adr/0039-claude-as-a-second-agent-runtime.md) | Claude as a second agent runtime, with a tool loop the factory owns | Accepted | 2026-12-09 |
| [ADR-0040](../../adr/0040-plan-station-with-a-code-gate-and-runs-that-start-now.md) | Station 2 writes a reviewed plan behind a code gate, and runs start now | Accepted; the impact files from refinement superseded by ADR-0048; starting runs by hand superseded by ADR-0051 | 2026-12-09 |
| [ADR-0041](../../adr/0041-factory-mark-as-logo-and-app-icon.md) | A factory mark replaces the Gitterwerk lattice as logo, favicon and app icon | Accepted | 2026-12-09 |
| [ADR-0042](../../adr/0042-ci-builds-each-commit-once.md) | CI builds each commit once: pull requests, and pushes to main | Accepted; the concurrency rule is superseded by ADR-0068 | 2026-12-09 |
| [ADR-0043](../../adr/0043-metrics-page-replaces-the-morning-report.md) | A metrics page and a list of the latest runs replace the morning report | Accepted | 2026-12-10 |
| [ADR-0044](../../adr/0044-grilling-rounds-inside-the-refinement-steps.md) | Grilling in rounds inside the refinement steps, decisions and open questions in the spec | Accepted | 2026-12-10 |
| [ADR-0045](../../adr/0045-refinement-context-and-new-features.md) | Refinement context as snapshots, and new features that get their Jira issue on approval | Accepted; reading PDF and Word files added by ADR-0046; the start form of a new feature superseded by ADR-0058 | 2026-12-10 |
| [ADR-0046](../../adr/0046-pdf-and-word-text-in-the-orchestrator.md) | The orchestrator reads the text of PDF and Word context files | Accepted | 2026-12-10 |
| [ADR-0047](../../adr/0047-review-board-files-viewed-one-pull-request.md) | The review board shows one pull request at a time and marks files viewed | Accepted | 2026-12-10 |
| [ADR-0048](../../adr/0048-impact-files-come-from-the-plan.md) | The Plan station finds the files to change; refinement ends with the examples | Accepted | 2026-12-11 |
| [ADR-0049](../../adr/0049-send-back-returns-to-the-rules.md) | A draft sent back returns to the rules, with the reason for the agent | Accepted | 2026-12-11 |
| [ADR-0050](../../adr/0050-scenario-check-against-todays-code.md) | The check against today's code is a button; it blocks only a draft that would change nothing | Accepted | 2026-12-11 |
| [ADR-0051](../../adr/0051-runs-start-on-plan-approval.md) | Approving a plan starts its run; the Jira issue type picks the run type | Accepted | 2026-12-11 |
| [ADR-0052](../../adr/0052-ears-rules-and-visible-and-hidden-feature-files.md) | EARS rules, and visible and hidden feature files | Accepted | 2026-12-11 |
| [ADR-0053](../../adr/0053-the-agent-writes-the-rules-and-examples.md) | The agent writes the rules and examples; issues named in the chat become context | Accepted; the one-line field for issues in the context column superseded by ADR-0071 | 2026-12-11 |
| [ADR-0054](../../adr/0054-first-run-wizard-writes-settings-through-the-backend.md) | The first-run wizard writes a settings file through the backend's `setup` command | Accepted | 2026-12-11 |
| [ADR-0055](../../adr/0055-github-issues-as-the-issue-tracker.md) | GitHub Issues as the issue tracker, with Jira-shaped keys | Accepted | 2026-12-11 |
| [ADR-0056](../../adr/0056-github-token-from-the-github-cli.md) | The GitHub token from the GitHub CLI's sign-in | Accepted | 2026-12-11 |
| [ADR-0057](../../adr/0057-the-factory-window-opens-the-wizard-by-navigation.md) | The factory's window opens the wizard through an address the app catches | Accepted | 2026-12-11 |
| [ADR-0058](../../adr/0058-new-feature-starts-in-the-chat.md) | A new feature starts in the chat, and the agent names it from its goal | Accepted | 2026-12-11 |
| [ADR-0059](../../adr/0059-first-run-wizard-asks-for-repository-urls-and-local-agent-logins.md) | The first-run wizard asks for repository addresses and uses the local agents' logins | Accepted | 2026-12-11 |
| [ADR-0060](../../adr/0060-claude-on-the-installed-cli.md) | Claude on the installed CLI, with the login it holds | Accepted | 2026-12-11 |
| [ADR-0061](../../adr/0061-generated-indexes-and-numbered-by-a-tool.md) | The ADR and requirement indexes are generated, and a tool takes the next number | Accepted | 2026-12-11 |
| [ADR-0062](../../adr/0062-api-notes-in-one-file-per-system-the-composition-root-in-partial-files.md) | API notes in one file per system, the composition root in partial files | Accepted; the CI change filter is superseded by ADR-0066 | 2026-12-11 |
| [ADR-0063](../../adr/0063-ci-fix-runs-add-a-commit-to-the-factory-s-own-pull-request.md) | CI fix runs add a commit to the factory's own pull request | Proposed | 2026-12-11 |
| [ADR-0064](../../adr/0064-demo-mode-keeps-its-own-database.md) | Demo mode keeps its own database | Accepted | 2026-12-11 |
| [ADR-0065](../../adr/0065-closing-the-window-asks-hide-or-quit.md) | Closing the window asks Hide or Quit | Superseded by ADR-0069 | 2026-12-11 |
| [ADR-0066](../../adr/0066-ci-runs-each-job-only-for-the-changes-it-checks.md) | CI runs each job only for the changes it checks | Accepted; pushes to main are superseded by ADR-0067 | 2026-12-11 |
| [ADR-0067](../../adr/0067-main-builds-every-job.md) | Main builds every job | Accepted | 2026-12-12 |
| [ADR-0068](../../adr/0068-runs-on-main-are-never-cancelled.md) | Runs on main are never cancelled | Accepted | 2026-12-12 |
| [ADR-0069](../../adr/0069-closing-the-window-asks-in-a-small-app-window.md) | Closing the window asks in a small app window | Accepted | 2026-12-12 |
| [ADR-0070](../../adr/0070-frameless-desktop-window-with-a-title-bar-in-the-ui.md) | Frameless desktop window with a title bar in the UI | Accepted | 2026-12-12 |
| [ADR-0071](../../adr/0071-the-grilling-round-as-tabs-proposals-in-the-chat-and-files-attached-in-the-answer-box.md) | The grilling round as tabs, proposals in the chat, and files attached in the answer box | Accepted | 2026-12-12 |
<!-- END generated: adrLog -->
`node tools/docs/docs.mjs generate` writes the decision log, each ADR with its title, status and date, to
`docs/generated/decision-log.md` (ADR-0071). It is not committed, so two branches that add an
ADR never edit the same lines. The ADR files are in [docs/adr/](../../adr/).
