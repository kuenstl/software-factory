# Implementation prompt: Software Factory workshop framework

How to use: create an empty repository named `software-factory`, start Claude Code in it, switch to plan mode, and paste everything below the line. Let it propose the plan for milestone 1, approve it, then continue milestone by milestone. Save this file as `docs/IMPLEMENTATION.md` in the repo so later sessions can reread it.

---

## Your task

Build **Software Factory**, a small orchestrator with a web UI that runs on a developer's laptop and runs AI coding agents against a team's on-prem stack (Jira Data Center, Bitbucket Data Center, TeamCity). It is the hands-on framework for a two-day workshop called "Die eigene Software Factory". Developers use it to refine tickets into specs, plan unattended agent runs that the laptop works through overnight, and review the resulting pull requests by risk. After the workshop the team keeps using it.

The framework is a reusable asset. Keep the core generic; only the connectors and the factory configuration are customer-specific.

Work in milestones (below). For each milestone: plan first, implement, write tests, run them, and commit with a clear message. Stop after each milestone and summarise what works, what is stubbed, and what you could not verify.

## Ground rules for you

1. **Never invent APIs.** For the GitHub Copilot SDK, Copilot CLI, Jira DC, Bitbucket DC and TeamCity REST APIs, check the installed package, its XML docs or samples, or the official docs before writing code against them. Record what you verified (package name, version, key types and calls, endpoint paths) in `docs/api-notes.md`. If something cannot be verified, mark it `// UNVERIFIED:` in code and list it in your milestone summary.
2. **Everything must run without customer systems.** Every external system has an interface plus an in-memory fake. A demo mode wires all fakes and a fake executor, so the full flow runs on a laptop with `dotnet run`.
3. **The orchestrator is the only component that holds Jira, Bitbucket and TeamCity tokens.** Executors never receive them. This is the core security property; do not weaken it for convenience.
4. Keep the code readable for C# developers who will extend it during the workshop: small classes, plain dependency injection, no clever abstractions, XML doc comments on extension points.
5. Keep `AGENTS.md` (and a `CLAUDE.md` that just points to it) short: build and test commands, project layout, the rules above. Put details in `docs/`.

## Reuse from agent-pipeline

An earlier proof of concept, `kuenstl/agent-pipeline` (SvelteKit/TypeScript on Cloudflare, every tool and agent simulated), already models much of this flow. Clone it next to this repo as read-only reference (`git clone https://github.com/kuenstl/agent-pipeline ../agent-pipeline`). Port its **concepts and data shapes** to C#. Do not copy its runtime: the Cloudflare Worker, Durable Object, browser storage, Artifactory and the deterministic agent mocks stay behind.

| Take from agent-pipeline | Where it lands in software-factory |
| --- | --- |
| `src/lib/application/refinement-chat.ts`: the assistant-led conversation (idea, why it matters, rules, Given/When/Then examples per rule, then an epic plan with one story per rule, each with `.feature` file and implementation plan) | Refinement chat (feature 1). Keep the conversation steps as a small state machine; the real agent fills each step instead of canned suggestions |
| `src/lib/domain/gherkin.ts`: parsing examples into steps, feature file naming, spec validation | Spec and hidden-scenario format. Hidden scenarios are `.feature` files per rule, stored in the orchestrator, never in the bundle |
| `src/lib/application/ports.ts`: `IssueTracker`, `SourceControl`, `BuildServer`, `ImplementationAgent`, `CodeReviewer` | Connector and executor interfaces. Keep the names where they fit; drop `ArtifactRepository` |
| `src/lib/domain/rules.ts`: Definition of Ready, Definition of Done, merge checks | Approval gate on the spec (DoR before a ticket can be planned) and advisory checks on the review board |
| `src/lib/infrastructure/mock/` and `src/lib/server/tool-api.ts`: simulated Jira, Bitbucket and TeamCity REST shapes and demo data | Starting point for the in-memory fakes and the demo data in milestone 1. Check the shapes against the real API docs before reusing them |
| `AGENTS.md`, `templates/`, `docs/adr/`, `docs/requirements/`, `scripts/check-*.sh`: requirements-first workflow with REQ and ADR IDs and a traceability check | Same lightweight structure here: `docs/requirements/` with REQ IDs per feature, `docs/adr/` for decisions (instead of a single `docs/decisions.md`), Gherkin acceptance tests tagged with REQ IDs (Reqnroll or similar for .NET) |

In milestone 1, write `docs/reuse-from-agent-pipeline.md` listing what you ported, from which file, and what you changed. Do not modify the agent-pipeline repo.

## Tech stack

- .NET (current LTS), ASP.NET Core, Blazor (interactive server rendering) for the UI. Since milestone 10 the UI is a SvelteKit app in `ui/` over a JSON API (ADR-0019, ADR-0028).
- GitHub Copilot SDK for .NET as the agent runtime in the orchestrator. Pin the version.
- EF Core with SQLite for run history, refinements, findings and the audit log.
- xUnit for tests. Integration tests use the fakes.
- Target host: **one developer's Windows 11 laptop per team**, running the app on Kestrel. There is no server, VM, IIS or build agent. During the day the team plans runs in the web UI; the laptop stays on overnight, plugged in and on the company network, and works through the planned runs; results are ready in the morning. Starting the factory is one command (`dotnet run` or a published `Factory.Web.exe`), plus an optional Windows Scheduled Task that starts it at logon. It must also run on Linux and macOS for development. Since ADR-0020 and ADR-0021 the factory also comes as a desktop app with an installer, and a team may host it on a Windows Server instead (milestone 10).
- The web UI listens on `https://localhost` only (.NET development certificate) and is never reachable from the network. The user is the developer signed in to the laptop; there is no login page, user allowlist or admin account. The audit log records the Windows user name (`Environment.UserName`). In demo mode, a fixed dev user.
- Package sources: NuGet and npm packages come from the customer's **Artifactory**, not from public registries. Keep the feed URLs configurable (`nuget.config`, `.npmrc`) and never hard-code nuget.org or registry.npmjs.org; for local development, the public feeds are the default.

Repository: `software-factory`, solution file `SoftwareFactory.slnx`. Suggested solution layout (adjust if you have a good reason, and say why):

```
src/
  Factory.Core/          domain model, run planner, context bundle, risk engine, patch guard
  Factory.Connectors/    Jira, Bitbucket, TeamCity clients + in-memory fakes
  Factory.Executors/     IExecutor, CopilotSdkExecutor, FakeExecutor
  Factory.Web/           Blazor UI, minimal API endpoints, background scheduler (now: JSON API, serves ui/)
tests/
  Factory.Tests/
factory/                 the team's factory configuration (see below), versioned in git
samples/demo-repo/       small C# project with tests, used in demo mode
docs/
```

## The factory configuration (what participants edit)

Participants change behaviour through files in `factory/`, not through code. The orchestrator reloads them per run and stores the git commit of `factory/` with every run so results are reproducible.

```
factory/
  prompts/
    implement-ticket/v1.md, v2.md     versioned run prompt templates
    add-tests/v1.md
    fix-flaky-test/v1.md
  refinement/
    system.md                         refinement agent instructions ("grilling": ask before writing)
    spec-template.md
  review/
    reviewer.md                       reviewer instructions
    skills/                           e.g. cpp-review.md, wpf-review.md
  risk-zones.yaml                     path globs -> tier (high, medium, low)
  run-types.yaml                      per run type: prompt, allowed tools, protected paths, budgets
  budgets.yaml                        max runs per night, AI Credits or token budget per run, timeout
```

Prompt templates use simple placeholders (`{{ticket.key}}`, `{{spec}}`, `{{definitionOfDone}}`, `{{impactFiles}}`). Each template must state goal, constraints, definition of done, and what to do when blocked: write an open question into the run report, do not guess.

## Core concepts

### Context bundle

The single input an executor receives. A folder (and a zip of it) per run:

```
bundle/
  task.md            ticket summary, description, acceptance criteria
  spec.md            approved spec from the refinement step
  prompt.md          rendered prompt template
  impact-files.txt   files suggested by the impact analysis
  run.json           run id, run type, prompt version, allowed and denied tools,
                     protected paths, test command that defines "done", budgets
  skills/            skills and custom agent definitions for this run type
```

Hidden acceptance scenarios are **never** in the bundle. They stay in the orchestrator's store and are only used to score the result afterwards (holdout set).

Store every bundle so a failed night can be replayed.

### Executors

```csharp
public interface IExecutor
{
    string Name { get; }
    Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, CancellationToken ct);
}
```

`ExecutionResult` contains: status, patch (unified diff), test results, run report (summary, open questions, steps taken), token usage broken down by context source where available, trajectory (JSON lines), duration.

- **CopilotSdkExecutor:** runs on the factory laptop. Creates a clean checkout of the branch in a per-run workspace folder (a git worktree per run, so several runs can work in parallel), starts a Copilot SDK session with only the bundle and the workspace, applies the tool allowlist (no network tools, no `git push`), enforces the budget and timeout, runs the test command, and collects the result. Uses the SDK's hooks or permission callbacks to enforce the allowlist, not just the prompt.
- **FakeExecutor:** returns a canned patch and report for the demo repo. Used in demo mode and tests.

### Patch guard

Before anything is pushed, the orchestrator checks the patch and rejects or flags it when it:
- touches protected paths (CI config such as `.teamcity/`, `AGENTS.md`, `factory/`, skills) unless the run type allows it,
- deletes tests, removes assertions, adds skip or ignore attributes, or weakens existing tests,
- exceeds the size limit for the run type.

Rejections appear in the morning report with the reason.

### Verification

After a run, the orchestrator applies the patch to a clean checkout, runs the test command, and runs the hidden scenarios for that ticket. It stores a scenario score per run (passed / total). Mutation testing on changed code started as an extension point with a no-op implementation; REQ-bgg8 and ADR-9x4h run Stryker.NET through it.

### Risk-based review

For each pull request the review engine:
1. Fetches the diff from Bitbucket and splits it into hunks with the surrounding function or method.
2. Assigns a tier per hunk: from `risk-zones.yaml` first, then an AI classification (bug risk, missing tests, spec deviation). The zone always wins over the AI. Change size and test changes are additional signals.
3. Runs a **fresh-context reviewer** session that never saw the implementation. It gets the hunk, its context, the matching spec section and the acceptance criteria.
4. Runs a second independent pass (different model or a reordered prompt) and only keeps findings both passes agree on.
5. Posts one Bitbucket comment per kept finding, anchored to the line, with severity and reason. Posting is a separate, explicit action in the UI (and optional auto-post per tier).

Review tiers are advisory in the tool; merge policy is enforced by Bitbucket merge checks, not by the framework. Never auto-merge.

## Features and UI pages

1. **Refinement chat.** Pick a Jira ticket. The agent first asks clarifying questions (grilling), then drafts a small spec from `spec-template.md`, hidden acceptance scenarios, an impact file list, and agent-sized sub-tasks. The user edits and approves. On approval: the spec is written back to Jira as a comment; sub-tasks follow when the plan is approved, from the plan's tasks and only for a plan of some size (ADR-d6mj); scenarios are stored in the orchestrator only. The agent can read the repository (read-only tools) for the impact analysis.
2. **Run planner.** Select approved specs, run type, prompt version(s) and executor, and schedule for tonight or start now. Support A/B: the same ticket with two prompt versions as two runs. Show the expected budget against the nightly limit.
3. **Scheduler.** Background service that starts planned runs in the configured night window, respects max parallel runs and budgets, and records everything. Because it runs on a laptop:
   - Keep the laptop awake for the duration of the night window (`SetThreadExecutionState` with `ES_SYSTEM_REQUIRED`), and release it when the last run ends.
   - Run a pre-flight check when the night window opens: on mains power, Jira, Bitbucket and Copilot reachable, enough free disk space. If a check fails, skip the night and say why in the morning report.
   - Survive interruptions: if the laptop restarts, loses the network or the app is stopped, mark the affected runs as interrupted (cause category infrastructure), and resume or re-queue the remaining runs when the app starts again inside the night window.
   - Default to max two parallel runs; the limit is in `budgets.yaml`.
4. **Results handling.** For each successful run: push a branch named `factory/<ticket>-<run>` via the orchestrator, open a Bitbucket PR with the run report as description, comment the PR link on the Jira ticket, and trigger the review.
5. **Morning report.** One page per night: runs, status, PRs, failures with a cause category (context, prompt, spec, missing tests, infrastructure), scenario scores, patch guard rejections, tokens per context source, A/B comparison, and suggested improvements to `AGENTS.md`, skills or prompts taken from the run reports' open questions.
6. **Review board.** Open factory PRs, hunks sorted by risk, findings with accept or dismiss, button to post to Bitbucket.
7. **Health and settings.** Connectivity checks for Jira, Bitbucket, TeamCity and Copilot, token expiry dates with a warning 14 days before expiry, current factory config commit, budgets, and a "ready for tonight" check (mains power, sleep settings, free disk space, planned runs).
8. **Audit log.** Who started, approved or posted what, and when.

## Security requirements

- Tokens are read from a secrets provider interface. Implementations: environment variables (dev only), an encrypted token file under `%LOCALAPPDATA%\SoftwareFactory\` protected with ASP.NET Core Data Protection using DPAPI for the current Windows user, and a stub for an external vault. Never leave keys unencrypted by setting a key folder without a protection method. Never read tokens from `appsettings.json`, never log them, mask them in any output. Expect the laptop to have BitLocker enabled; the health page warns if it is not.
- Treat ticket text, PR comments and repository content as untrusted input. They go into prompts only as clearly delimited data, and agents never get network or push tools.
- Trajectories and run reports are sensitive: store them with restricted file permissions and do not expose them without authentication.
- Every outbound write (Jira comment, branch push, PR, Bitbucket comment) goes through one place in the code and is recorded in the audit log.
- HTTPS only, and bound to localhost only, outside demo mode. Fail at startup if the configuration would listen on a network interface.

## Milestones

Each milestone ends with green tests and a commit.

1. **Skeleton and demo mode.** Solution layout, configuration, EF Core model and migrations (Ticket, Refinement, Run, RunResult, ReviewFinding, AuditEntry), fakes for Jira, Bitbucket and TeamCity, FakeExecutor, `samples/demo-repo`, empty UI shell with navigation, `AGENTS.md`. Done when `dotnet run` starts the UI in demo mode and tests pass.
2. **Connectors.** Real Jira DC, Bitbucket DC and TeamCity REST clients behind the interfaces, with contract tests that run against the fakes and a recorded-response test per call. Done when `docs/api-notes.md` lists every endpoint used with a link to its documentation.
3. **Factory configuration and context bundle.** Loading and validating `factory/`, prompt rendering, bundle creation, bundle storage and replay. Done when a bundle for a demo ticket is produced and validated by tests.
4. **Copilot SDK executor.** Spike first: a minimal session that answers a prompt in a scratch workspace, notes in `docs/api-notes.md`. Then the full executor with allowlist, budget, timeout, test run and result collection. Done when a real run against the demo repo produces a patch and report (manual check, since it needs a Copilot login), and the FakeExecutor path is covered by tests.
5. **Refinement chat.** UI, agent session, spec and scenario output, approval, Jira write-back. Done when a demo ticket can be refined and approved end to end in demo mode.
6. **Run planner, scheduler, patch guard, verification, results handling, morning report.** Done when a planned demo night runs through the FakeExecutor and produces a morning report with a rejected patch, a scenario score and an A/B comparison.
7. **Risk-based review.** Hunk extraction, risk zones, AI classification, fresh-context reviewer, two-pass agreement, review board, Bitbucket comments. Done when a demo PR shows risk-sorted hunks and posts comments to the fake Bitbucket.
8. **Overnight operation on the laptop.** Keep-awake during the night window, pre-flight check, interruption handling and resume, parallel runs in separate worktrees, the "ready for tonight" check on the health page, an optional Scheduled Task that starts the app at logon. Done when a demo night survives a simulated restart and network loss in tests and the morning report shows the interrupted runs.
9. **Hardening.** Secrets providers, audit log page, health page with token expiry and BitLocker check, localhost-only binding with a startup check, and a setup guide in `docs/setup-laptop.md`: install from Part A of the preparation document, power and sleep settings, Windows Update active hours, token setup and rotation as a PowerShell script, NuGet and npm sources pointing to Artifactory, starting the factory for the night.
10. **Desktop app and server hosting** (ADR-0019, ADR-0020, ADR-0021). A JSON API for every page (REQ-019, done), a SvelteKit UI in `ui/` that replaced the Blazor pages (done, ADR-0028), desktop hosting with a per-start token and a Tauri app in `desktop/` with the backend as sidecar and a per-user NSIS installer (REQ-017), and server hosting as a Windows Service with Windows authentication and an install script (REQ-018). The plan is in `docs/desktop-and-server.md`.

## Out of scope

Auto-merge, hosting on a server or VM, running agents on TeamCity build agents, multi-user access over the network, GitHub-hosted repositories, multi-tenant use, a plugin system, digital twins of external systems beyond the fakes.

## When you are unsure

Prefer the simpler option, write down the decision and the alternative as an ADR in `docs/adr/`, and continue. Ask me only when a choice changes the security model or the workshop flow.
