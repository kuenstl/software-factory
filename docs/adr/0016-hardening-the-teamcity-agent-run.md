# ADR-0016: Hardening the TeamCity agent run: the agent is treated as hostile after it starts

- **Status:** Accepted; when the token is removed is superseded by ADR-0018
- **Date:** 2026-11-23
- **Requirements:** REQ-014, QUAL-001; AGENTS.md rule 5
- **Supersedes:** the link lifetime of ADR-0015 (15 minutes)

## Context

A review of milestone 8 found that the build script trusted the workspace after
the agent had run in it: the agent could rewrite the test command, plant files
and git hooks for the next run on the same agent, and the tests, which are code
the agent wrote, ran with the Copilot token in their environment. The CLI's fixed
rules did not deny network access unless a run type did. A 15-minute link expired
before a build that waited for a busy agent could download it.

## Decision

- **Read first, then run the agent.** The script reads the base commit, the
  timeouts, the test command, the prompt and the CLI arguments into variables
  before the agent starts; the CLI also denies writes to `.factory/agent/`,
  `.factory/bundle/`, `.factory/out/` and `factory-out/`, and the script removes
  anything the agent left in `factory-out/`.
- **No token for the agent's code.** The script unsets `COPILOT_GITHUB_TOKEN`
  right after the CLI exits and runs the tests with `env -u`.
- **A clean tree every time.** Forced checkout, hard reset and `git clean` at the
  base commit, git hooks removed and never run (`core.hooksPath=/dev/null`).
- **No network, whatever the run type says.** `url` and the network commands of
  the local `ToolPolicy` are always denied; a run type that allows `url` or every
  shell command is refused.
- **Timeouts that add up.** The tests get their own limit (`TestTimeout`, 15
  minutes); the executor waits for queue allowance plus run timeout plus test
  timeout; `executionTimeoutMin` is 90.
- **Links last as long as the queue wait.** `LinkLifetime` defaults to 30
  minutes and may not be shorter than `QueueAllowance` (checked at startup). It
  is still single use.
- **The prompt stays a `-p` argument**, limited to 100 KiB, because reading it
  from stdin is not documented for `-p`.

## Consequences

- The tests still run with the agent machine's network; `docs/teamcity.md` asks
  teams to block outbound traffic of the agents if that matters to them.
- A link is valid for up to 30 minutes instead of 15; it still works only once.
- The prompt is visible in the agent's process list; it holds no secret.
