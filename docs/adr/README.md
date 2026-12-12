# Architecture decision records

New decision: `node tools/docs/docs.mjs new adr "Title"` copies [template.md](template.md)
under the next free number (the highest on `origin/main` or in your tree, plus one). Never
edit the decision of an accepted ADR; supersede it. `DocumentationTests` and
`node tools/docs/docs.mjs check` fail when two files share a number: when main took your
number first, `node tools/docs/docs.mjs renumber` moves your new ADRs after main's and
rewrites their references in the files your branch changed (ADR-0071).

<!-- BEGIN generated: adrIndex (node tools/docs/docs.mjs generate) -->
| ADR | Title | Status |
| --- | --- | --- |
| [ADR-0001](0001-record-architecture-decisions.md) | Record architecture decisions | Accepted |
| [ADR-0002](0002-solution-layout.md) | Solution layout and dependency direction | Accepted |
| [ADR-0003](0003-demo-mode-with-fakes.md) | Demo mode with in-memory fakes and a FakeExecutor | Accepted; "`Production` mode fails at startup" is superseded by ADR-0033 |
| [ADR-0004](0004-ef-core-with-sqlite.md) | EF Core with SQLite | Accepted |
| [ADR-0005](0005-testing-stack.md) | xUnit and Reqnroll in one test project; documentation checks as tests | Accepted |
| [ADR-0006](0006-dotnet-10-blazor-server.md) | .NET 10 LTS, Blazor interactive server, pinned packages | Accepted; the Blazor UI is superseded by ADR-0019 |
| [ADR-0007](0007-connectors-rest-git-and-recordings.md) | Connectors over plain HttpClient, pushes with git, recordings from vendor docs | Accepted |
| [ADR-0008](0008-factory-configuration-and-bundles.md) | Factory configuration in YAML and Markdown, bundles as validated folder plus zip | Accepted |
| [ADR-0009](0009-ui-in-the-company-brand.md) | The UI follows the Künstl brand, with self-hosted fonts and a "Needs you" overview | Superseded by ADR-0011 |
| [ADR-0010](0010-copilot-sdk-executor.md) | Copilot SDK executor with a local source repository and a policy in code | Accepted |
| [ADR-0011](0011-clean-light-ui-with-green-accents.md) | A clean, light UI with green accents replaces the print-style brand look | Accepted; mark superseded by ADR-0041 |
| [ADR-0012](0012-refinement-chat.md) | Refinement as a pure state machine, agents behind a port, one outbound writer | Accepted; the plan step superseded by ADR-0048 |
| [ADR-0013](0013-night-pipeline-in-the-orchestrator.md) | The night runs in the orchestrator: in-process scheduler, guard before verification, verification on a clean clone | Accepted; the morning report superseded by ADR-0043 |
| [ADR-0014](0014-risk-based-review.md) | Risk-based review per hunk: zone first, two fresh reviewer passes, posting only on request | Accepted; "the zone always wins" is superseded by ADR-0018 |
| [ADR-0015](0015-teamcity-executor.md) | TeamCity executor: one-time bundle link, Copilot CLI on the agent, results as artifacts | Accepted; the link lifetime is superseded by ADR-0016 |
| [ADR-0016](0016-hardening-the-teamcity-agent-run.md) | Hardening the TeamCity agent run: the agent is treated as hostile after it starts | Accepted; when the token is removed is superseded by ADR-0018 |
| [ADR-0017](0017-untrusted-code-outside-the-tool-policy.md) | Code the agent wrote runs outside the tool policy | Accepted |
| [ADR-0018](0018-agent-code-shares-the-orchestrators-account.md) | Agent code shares the orchestrator's account: isolated git, guarded outbound writes, a verified base | Accepted |
| [ADR-0019](0019-spa-ui-over-a-json-api.md) | A SvelteKit single-page UI over a JSON API replaces the Blazor Server UI | Accepted |
| [ADR-0020](0020-desktop-app-with-tauri-and-a-backend-sidecar.md) | Desktop app with Tauri and the backend as a per-user sidecar | Accepted; CORS for the Tauri origins is superseded by ADR-0030 |
| [ADR-0021](0021-hosting-on-windows-server.md) | The same backend runs on a Windows Server as a service for the team | Accepted |
| [ADR-0022](0022-svelte-ui-under-ui-during-the-migration.md) | The Svelte UI is served under /ui/ while the Blazor pages remain | Superseded by ADR-0028 |
| [ADR-0023](0023-workshop-2026-agenda-additions.md) | Additions for the 2026 workshop agenda | Accepted; the morning report superseded by ADR-0043 |
| [ADR-0024](0024-arc42-coverage-gate-and-ci.md) | arc42 documentation, a ratcheting coverage gate and CI | Accepted; coverlet.msbuild is superseded by ADR-0029, the CI triggers by ADR-0042 |
| [ADR-0025](0025-component-tests-for-blazor-pages.md) | Component tests for the Blazor pages with bUnit | Superseded by ADR-0028 |
| [ADR-0026](0026-review-first-diff-view.md) | A review-first diff view with findings at their lines | Accepted; per-hunk marks and `j`/`k`, `r` superseded by ADR-0047 |
| [ADR-0027](0027-playwright-end-to-end-tests-of-the-ui.md) | Playwright end-to-end tests of the Svelte UI against demo mode | Accepted |
| [ADR-0028](0028-svelte-ui-at-the-root-without-blazor.md) | The Svelte UI is served at the root and the Blazor pages are removed | Accepted |
| [ADR-0029](0029-coverage-with-the-coverlet-collector.md) | Coverage is measured with coverlet's VSTest collector | Accepted |
| [ADR-0030](0030-desktop-hosting-and-the-protected-secret-store.md) | Desktop hosting serves the UI itself, and tokens are kept with Data Protection | Accepted |
| [ADR-0031](0031-bug-fixing-triage-model-routing-and-retrospectives.md) | Bug-fix runs with fail-to-pass verification, triage, a model per run type and factory retrospectives | Accepted; the morning report superseded by ADR-0043 |
| [ADR-0032](0032-live-updates-over-server-sent-events.md) | Live updates are Server-Sent Events that name the changed areas | Accepted |
| [ADR-0033](0033-real-mode-on-the-desktop-backend.md) | Real mode runs on the desktop backend with the protected store and the Copilot agent | Accepted |
| [ADR-0034](0034-source-control-system-chosen-in-the-orchestrator-settings.md) | The source control system is chosen in the orchestrator's settings | Accepted; naming superseded by ADR-0035 |
| [ADR-0035](0035-neutral-names-and-github-actions-build-server.md) | Vendor-neutral names, and GitHub Actions as a build server | Accepted |
| [ADR-0036](0036-open-source-under-the-mit-license.md) | Open source under the MIT License | Accepted |
| [ADR-0037](0037-server-hosting-details.md) | Server hosting signs in with Negotiate and an AD role, on one HTTPS endpoint | Accepted |
| [ADR-0038](0038-desktop-app-starts-the-backend-detached.md) | The desktop app starts the backend detached and shows it in a plain webview | Accepted; closing the window and "Quit" superseded by ADR-0065 |
| [ADR-0039](0039-claude-as-a-second-agent-runtime.md) | Claude as a second agent runtime, with a tool loop the factory owns | Accepted |
| [ADR-0040](0040-plan-station-with-a-code-gate-and-runs-that-start-now.md) | Station 2 writes a reviewed plan behind a code gate, and runs start now | Accepted; the impact files from refinement superseded by ADR-0048; starting runs by hand superseded by ADR-0051 |
| [ADR-0041](0041-factory-mark-as-logo-and-app-icon.md) | A factory mark replaces the Gitterwerk lattice as logo, favicon and app icon | Accepted |
| [ADR-0042](0042-ci-builds-each-commit-once.md) | CI builds each commit once: pull requests, and pushes to main | Accepted; the concurrency rule is superseded by ADR-0068 |
| [ADR-0043](0043-metrics-page-replaces-the-morning-report.md) | A metrics page and a list of the latest runs replace the morning report | Accepted |
| [ADR-0044](0044-grilling-rounds-inside-the-refinement-steps.md) | Grilling in rounds inside the refinement steps, decisions and open questions in the spec | Accepted |
| [ADR-0045](0045-refinement-context-and-new-features.md) | Refinement context as snapshots, and new features that get their Jira issue on approval | Accepted; reading PDF and Word files added by ADR-0046; the start form of a new feature superseded by ADR-0058 |
| [ADR-0046](0046-pdf-and-word-text-in-the-orchestrator.md) | The orchestrator reads the text of PDF and Word context files | Accepted |
| [ADR-0047](0047-review-board-files-viewed-one-pull-request.md) | The review board shows one pull request at a time and marks files viewed | Accepted |
| [ADR-0048](0048-impact-files-come-from-the-plan.md) | The Plan station finds the files to change; refinement ends with the examples | Accepted |
| [ADR-0049](0049-send-back-returns-to-the-rules.md) | A draft sent back returns to the rules, with the reason for the agent | Accepted |
| [ADR-0050](0050-scenario-check-against-todays-code.md) | The check against today's code is a button; it blocks only a draft that would change nothing | Accepted |
| [ADR-0051](0051-runs-start-on-plan-approval.md) | Approving a plan starts its run; the Jira issue type picks the run type | Accepted |
| [ADR-0052](0052-ears-rules-and-visible-and-hidden-feature-files.md) | EARS rules, and visible and hidden feature files | Accepted |
| [ADR-0053](0053-the-agent-writes-the-rules-and-examples.md) | The agent writes the rules and examples; issues named in the chat become context | Accepted; the one-line field for issues in the context column superseded by ADR-0071 |
| [ADR-0054](0054-first-run-wizard-writes-settings-through-the-backend.md) | The first-run wizard writes a settings file through the backend's `setup` command | Accepted |
| [ADR-0055](0055-github-issues-as-the-issue-tracker.md) | GitHub Issues as the issue tracker, with Jira-shaped keys | Accepted |
| [ADR-0056](0056-github-token-from-the-github-cli.md) | The GitHub token from the GitHub CLI's sign-in | Accepted |
| [ADR-0057](0057-the-factory-window-opens-the-wizard-by-navigation.md) | The factory's window opens the wizard through an address the app catches | Accepted |
| [ADR-0058](0058-new-feature-starts-in-the-chat.md) | A new feature starts in the chat, and the agent names it from its goal | Accepted |
| [ADR-0059](0059-first-run-wizard-asks-for-repository-urls-and-local-agent-logins.md) | The first-run wizard asks for repository addresses and uses the local agents' logins | Accepted |
| [ADR-0060](0060-claude-on-the-installed-cli.md) | Claude on the installed CLI, with the login it holds | Accepted |
| [ADR-0061](0061-generated-indexes-and-numbered-by-a-tool.md) | The ADR and requirement indexes are generated, and a tool takes the next number | Accepted |
| [ADR-0062](0062-api-notes-in-one-file-per-system-the-composition-root-in-partial-files.md) | API notes in one file per system, the composition root in partial files | Accepted; the CI change filter is superseded by ADR-0066 |
| [ADR-0063](0063-ci-fix-runs-add-a-commit-to-the-factory-s-own-pull-request.md) | CI fix runs add a commit to the factory's own pull request | Proposed |
| [ADR-0064](0064-demo-mode-keeps-its-own-database.md) | Demo mode keeps its own database | Accepted |
| [ADR-0065](0065-closing-the-window-asks-hide-or-quit.md) | Closing the window asks Hide or Quit | Superseded by ADR-0069 |
| [ADR-0066](0066-ci-runs-each-job-only-for-the-changes-it-checks.md) | CI runs each job only for the changes it checks | Accepted; pushes to main are superseded by ADR-0067 |
| [ADR-0067](0067-main-builds-every-job.md) | Main builds every job | Accepted |
| [ADR-0068](0068-runs-on-main-are-never-cancelled.md) | Runs on main are never cancelled | Accepted |
| [ADR-0069](0069-closing-the-window-asks-in-a-small-app-window.md) | Closing the window asks in a small app window | Accepted |
| [ADR-0070](0070-frameless-desktop-window-with-a-title-bar-in-the-ui.md) | Frameless desktop window with a title bar in the UI | Accepted |
| [ADR-0071](0071-the-grilling-round-as-tabs-proposals-in-the-chat-and-files-attached-in-the-answer-box.md) | The grilling round as tabs, proposals in the chat, and files attached in the answer box | Accepted |
<!-- END generated: adrIndex -->
The index is not committed (ADR-0071): `node tools/docs/docs.mjs generate` writes it to `docs/generated/adr-index.md`.
On GitHub, the file list of this folder is the index: every ADR is named by its number.
