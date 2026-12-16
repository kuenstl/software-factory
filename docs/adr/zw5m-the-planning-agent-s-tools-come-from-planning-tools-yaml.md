# ADR-zw5m: The planning agent's tools come from planning-tools.yaml

- **Status:** Accepted; a bare `shell` in `allowedTools` withdrawn by ADR-34y8
- **Date:** 2026-12-15
- **Requirements:** REQ-010, REQ-034, QUAL-001, QUAL-004

## Context

ADR-0040 gave the planning agent of Station 2 a read-only tool policy, fixed in code
(`CopilotPlanningAgent`). A team that wants its planner to build the code or run a test while it
researches (for example `dotnet build` to see the projects, or `dotnet test --list-tests` to find
the tests a task should extend) has to change the code. Run types already list their tools in
`run-types.yaml` (`allowedTools`, `deniedTools`), and the team changes the factory in `factory/`,
not in code (REQ-010).

## Decision

- **An optional `factory/planning-tools.yaml`** holds `allowedTools` and `deniedTools` for the
  research, plan and split sessions, in the patterns of `run-types.yaml`: `read`, `shell`,
  `shell(<command>)`. Without the file, or without `allowedTools`, the agent may only read, as
  before. The file is loaded and validated with the rest of `factory/` and read again for every
  write, so an edit takes effect at the next plan.
- **The planner never writes.** `write` in `allowedTools` is a problem: a plan is the agent's
  answer, not a change in the source repository. `deniedTools` may also name `write` and `url`.
  Any other entry is a problem, so a typo does not silently take a tool away.
- **The hard rules of `ToolPolicy` stay** whatever the file says: no network, no URLs, no
  commands that chain, pipe or substitute, no git command that reaches a remote, nothing outside
  the source repository, no MCP tools (QUAL-001, QUAL-004).
- The tools travel with the `PlanningPrompt`, which the orchestrator builds from `factory/` for
  every step; the planning agent stays free of configuration loading.

This supersedes ADR-0040's "a Copilot session with a read-only tool policy" in part: the
policy is read-only by default and the team's file may add shell commands.

## Alternatives

- A `planning` entry in `run-types.yaml`: planning is not a run type (no prompt folder, test
  command, patch size or autonomy), and every run type's required keys would not fit it.
- Allowing `write`: the planner works in the source repository that runs and the refinement
  agent read; a write there would leak into them.
- Keeping the policy in code: every team that wants a build during research forks the factory.

## Consequences

- A team can let the planner run commands such as `dotnet build` while it researches. Those
  commands run in the source repository and may leave build output there (`bin/`, `obj/`),
  which git ignores.
- An allowed command such as `dotnet build` runs the repository's code as the orchestrator's
  account, as in a run (RISK-001), and here in the source repository, not in a fresh clone. The
  default stays read-only; a team opts in per command.
- A shell command costs time from the planning step's fixed five-minute budget.
- The health page reports a wrong `planning-tools.yaml` like any other file of `factory/`.
