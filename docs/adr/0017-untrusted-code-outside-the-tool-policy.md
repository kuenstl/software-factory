# ADR-0017: Code the agent wrote runs outside the tool policy

- **Status:** Accepted
- **Date:** 2026-11-25
- **Requirements:** REQ-004, REQ-005, REQ-007, REQ-012, REQ-013, REQ-014, QUAL-001, QUAL-004, QUAL-005

## Context

The tool policy (ADR-0010) and the Copilot CLI rules (ADR-0016) decide what the agent may ask
for. They do not see what happens when an allowed command runs code the agent wrote:
`dotnet test` during the session, the executor's test command, verification on the
orchestrator and the test step on a TeamCity agent. A security review found that such code

- inherited the orchestrator's environment, including the development secrets
  (`FACTORY_SECRET_*`), and no network sandbox stops it sending them out;
- could write `.git/config` (for example `core.fsmonitor`), which git then ran when the
  executor collected the patch;
- could, on a TeamCity agent, replace `factory-out/patch.diff` after it was collected, and the
  patch guard skipped a plain `---`/`+++` diff, binary patches, symbolic links and test files
  moved out of the tests, all of which `git apply` applies;
- could plant a symbolic link the review then read a file of the orchestrator through.

The review also found that a failing test command counted as passing when its output had a
summary line, that the night runner stopped executors before their own limits, that a failed
Jira comment lost the pull request a run had opened, and that a file path could end an
`<untrusted-data>` tag through its `source` attribute.

## Decision

1. **No secrets in untrusted processes.** `Factory.Core/Secrets/ChildEnvironment` removes the
   development secrets and every variable whose name looks like a credential. `ProcessRunner`
   (test command, verification, git) and the Copilot runtime (`CopilotClientOptions.Environment`)
   use it.
2. **Git runs nothing a workspace names.** Every git call of the executors passes
   `core.hooksPath=/dev/null`, `core.fsmonitor=false` and `--no-replace-objects`; diffs add
   `--no-ext-diff --no-textconv`. The `.git/config` written at clone time is restored before the
   patch is collected, on the orchestrator and in the agent script. Writes into a `.git` folder
   are denied by the tool policy.
3. **The guard rejects what it cannot read.** The diff parser follows hunk line counts and
   reports every line it does not understand; the guard rejects those, binary patches, symbolic
   links, submodules, git metadata and test files moved out of the tests. Protected paths match
   the same way in the guard and the tool policy (`ProtectedPaths`), in any folder and regardless
   of case.
4. **The agent script seals its outputs.** The hashes of the patch, run report and usage file
   are kept in the script's memory while the tests run; a changed file is removed.
5. Smaller fixes: the exit code decides whether tests failed; executors declare an `Overhead`
   the night runner adds to the run's timeout; the branch and pull request are recorded as soon
   as they exist and a later failure ends the run `Failed` (infrastructure); the review never
   reads through a symbolic link; the tool policy resolves links before deciding a path is in
   the workspace; `UntrustedData` escapes its `source` attribute.

## Alternatives

- **An allowlist of environment variables.** Safer against unusual names, but which variables
  `dotnet`, NuGet and the Copilot runtime need differs by host and proxy; a denylist is the
  simpler option until the production hosts are known (RISK-007).
- **Accept binary patches and check only text.** A binary test file would then hide skipped or
  removed tests from the guard. Agents of the current run types never need binaries.
- **Run tests in a container.** The real fix for RISK-004 and RISK-006, but it needs container
  hosts the workshop does not have; it stays the next step.

## Consequences

- An agent cannot read the orchestrator's tokens from its environment or make git run its
  commands. A run type that needs binary files cannot use the factory until the guard learns
  to check them.
- Agent code still runs with the account's file and network access (RISK-004, RISK-006).
- `IExecutor` has a new member, `Overhead`; new executors must say how long they need after the
  run's timeout.
