# ADR-0015: TeamCity executor: one-time bundle link, Copilot CLI on the agent, results as artifacts

- **Status:** Accepted; the link lifetime is superseded by ADR-0016
- **Date:** 2026-11-23
- **Requirements:** REQ-014, QUAL-001, QUAL-006

## Context

Some teams will not run AI agents on the orchestrator VM. The brief asks for a
TeamCity executor: a dedicated build configuration, a one-time short-lived URL
for the bundle, only the Copilot token for the build, the Copilot CLI headless
with explicit allow and deny rules, and the results as artifacts. It must work
against the fake TeamCity in demo mode and in tests.

## Decision

- **The executor runs in the orchestrator.** `TeamCityExecutor` (Factory.Executors)
  uses the `IBuildServer` port; the TeamCity client and its token stay in
  Factory.Connectors, so Executors still never reference Connectors. The trigger
  goes through `OutboundWriter.TriggerTeamCityBuildAsync` (audited; the audit
  names password parameters, never values).
- **Password parameters are part of the port.** `TriggerBuildAsync` takes a
  separate `passwords` map, sent with `type.rawValue = "password"`. A token cannot
  end up in a plain parameter by mistake.
- **One-time links in memory.** `BundleLinks` keeps only the SHA-256 of a
  32-byte random token, works once, expires after 15 minutes, and is served by
  the anonymous endpoint `GET /factory/bundles/{token}` (404 otherwise, audited
  either way). `OrchestratorUrl` must be HTTPS.
- **The script travels with the bundle.** The zip holds the bundle, the agent
  script `teamcity/factory-ai-run.sh` (embedded at build time), the prompt, the
  CLI arguments one per line, the base commit, the test command and the timeout.
  The DSL only downloads, unpacks and starts it, so the build configuration
  rarely changes and the script is tested here (`AgentScriptTests`).
- **The orchestrator decides the status** from the artifacts, with the same
  rules as the CopilotSdkExecutor (shared `RunReportFile` and `TestCommand`).
- **Demo mode** runs the same executor against the fake TeamCity, whose
  `Agent` hook (`DemoTeamCityAgent`) redeems the link and returns the canned
  patch. The fake runs a build when it is first read, so nothing depends on time.

## Consequences

- Links do not survive a restart of the orchestrator.
- The token budget is checked after the run, since the CLI cannot stop at a
  token count; the usage file's shape is unverified.
- The orchestrator does not cancel builds; TeamCity's execution timeout does.
- Some DSL details could not be verified; `docs/teamcity.md` lists what must be
  checked on the customer's TeamCity and agents.
