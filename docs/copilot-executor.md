# Copilot SDK executor: setup and manual check

The `CopilotSdkExecutor` runs an agent on the orchestrator VM (REQ-014,
ADR-0010). Automated tests cover everything around the agent with a scripted
runtime; a real Copilot session needs a login and is checked by hand.

## What you need

- .NET 10 SDK and git.
- A GitHub account with Copilot. Either log in once with the Copilot CLI
  (`copilot` → `/login`) as the user the orchestrator runs as, or provide a
  token as the secret `copilot-token` (development: environment variable
  `FACTORY_SECRET_COPILOT_TOKEN`). This is the only token an executor holds.
- The Copilot CLI runtime: either build with `-p:CopilotSkipCliDownload=false`
  (downloads runtime 1.0.112 from GitHub releases and checks its SHA-256), or
  install the CLI and set `Factory:Executors:CopilotSdk:CliPath`.

## Manual check (milestone 4 "done")

From the repository root:

```bash
dotnet build tools/Factory.CopilotCheck -p:CopilotSkipCliDownload=false

# 1. Spike: one prompt in an empty folder, every tool denied.
dotnet run --project tools/Factory.CopilotCheck --no-build -- spike

# 2. Real run: ACME-101 against a git copy of samples/demo-repo.
dotnet run --project tools/Factory.CopilotCheck --no-build -- run [--model <id>]
```

Expected for `run`: status `Succeeded`, the test command `dotnet test` with
about 9 passed and 0 failed, a summary, and `patch.diff` plus
`trajectory.jsonl` in the folder it prints. Check in the trajectory that:

- every tool request has a decision with a reason;
- nothing outside the workspace was read or written;
- no `git push`, URL fetch or chained command was allowed;
- the agent's `dotnet test` did not see the Copilot token (RISK-008): add a test
  to the demo repository that prints whether `COPILOT_GITHUB_TOKEN`, `GH_TOKEN` or
  `GITHUB_TOKEN` is set, and look for it in the test output.

Please report the output (or paste `trajectory.jsonl`) so the UNVERIFIED items
in `docs/api-notes.md` can be closed.

## Enable it in the orchestrator

```json
"Factory": {
  "Executors": {
    "CopilotSdk": { "Enabled": true, "Model": null, "CliPath": null, "TokenSecret": "copilot-token" }
  }
}
```

It then appears on the health page next to `fake`, and the refinement chat uses a Copilot agent (read-only in the source repository) instead of the demo agent. The scheduler starts runs
on it from milestone 6.

## How a run is contained

- The workspace is a fresh clone of a **local** source repository the
  orchestrator keeps in sync; the executor never talks to Bitbucket.
- The bundle sits read-only in `.factory/bundle/`; the agent writes
  `.factory/run-report.md`. Git ignores `.factory/`, so neither reaches the patch.
- Every permission request goes through `ToolPolicy`. It denies, whatever
  `run-types.yaml` says: URL fetches, MCP and unknown tools, network commands,
  `git` commands that reach a remote, commands that chain, pipe, redirect or
  substitute, reads and writes outside the workspace, writes under protected
  paths or the bundle.
- The timeout and the token and premium-request budget stop the session; the
  partial patch is kept and the tests are not run.
