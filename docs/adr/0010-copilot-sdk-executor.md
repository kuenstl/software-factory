# ADR-0010: Copilot SDK executor with a local source repository and a policy in code

- **Status:** Accepted
- **Date:** 2026-11-20
- **Requirements:** REQ-014, QUAL-001, QUAL-004

## Context

The brief asks for a per-run clean checkout, a Copilot SDK session with only
the bundle and the workspace, and an allowlist enforced through SDK hooks or
permission callbacks, not just the prompt. Cloning from Bitbucket needs a
token, and executors must never hold one.

## Decision

- **Workspace source:** the executor clones from a local git repository the
  orchestrator keeps in sync (`WorkspaceInfo.SourceRepository`) and checks out
  the run's base commit. No token, no network.
- **Policy in code:** `ToolPolicy` decides every request the SDK's
  `OnPermissionRequest` callback receives, with deny-by-default and hard rules
  that no run type can lift (network, remote git, chaining, outside the
  workspace, protected paths, the bundle). `OnPreToolUse` only records.
- **One SDK class:** `CopilotSdkRuntime` behind `IAgentRuntime` is the only
  code that touches the SDK; tests drive the executor with a scripted runtime.
- **Bundle and report in `.factory/`:** excluded through `.git/info/exclude`,
  so they never reach the patch.
- **Budget and timeout:** a linked cancellation stops the session; the patch
  so far is kept, the tests are not run.
- **Offline builds:** `CopilotSkipCliDownload=true` by default; the runtime is
  bundled on demand or installed on the VM.

## Alternatives

- Executor clones from Bitbucket with its own read token: simpler, but breaks
  the core security property.
- Orchestrator prepares the checkout and passes a folder: equivalent safety,
  but the brief puts the clean checkout in the executor and replays become
  harder to reason about.
- Enforcing tools with `AvailableTools`/`ExcludedTools` names: depends on the
  runtime's tool names, which are not a documented contract; kept as a later
  hardening once verified.
- Running the agent in a container: stronger isolation, not available on the
  customer's Windows VM; recorded as RISK-001 in [arc42 §11](../architecture/arc42/11-risks-and-technical-debt.md).

## Consequences

The policy only sees what the runtime asks permission for; a built-in tool
that acts without asking is outside it (RISK-002, UNVERIFIED in docs/api-notes.md). The
agent process runs as the orchestrator's account on the VM.
