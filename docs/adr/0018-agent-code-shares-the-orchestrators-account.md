# ADR-0018: Agent code shares the orchestrator's account: isolated git, guarded outbound writes, a verified base

- **Status:** Accepted
- **Date:** 2026-11-25
- **Requirements:** REQ-001, REQ-003, REQ-004, REQ-005, REQ-007, REQ-012, REQ-014, REQ-015, QUAL-001, QUAL-005, QUAL-006
- **Supersedes:** "the zone always wins" of ADR-0014; where the TeamCity script removes the Copilot token (after the CLI) of ADR-0016

## Context

A second security review (2026-11-25) started from ADR-0017's consequence: agent code still
runs with the orchestrator account's file and network access (RISK-001, RISK-004, RISK-006).
It found that this undoes more than ADR-0017 says:

- **Secrets are readable anyway.** Keeping secrets out of a child's environment does not stop
  code of the same account from reading the parent's `/proc/<pid>/environ` and memory on Linux,
  the factory's database, or its secrets store. "No network" does not stop it from sending them:
  whatever lands in the patch or the run report is published to Bitbucket by the factory itself.
  The run report was read through a symbolic link, so a planted link published any file the
  account could read.
- **Git trusts the account's configuration.** `GitCliPusher` ran git with the global and system
  configuration and hooks while the Bitbucket token was in its environment. Agent code that wrote
  `~/.gitconfig` (`core.hooksPath`, `url.<x>.insteadOf`) received the token at the next push.
  The executors' and the orchestrator's other git calls read the same files.
- **A TeamCity agent keeps `.git/` between builds.** The tests of one run could write filters and
  attributes into `.git/`; the next run's first `git checkout` ran them while that run's Copilot
  token was still in the environment. The script also took the tampered `.git/config` as its
  trusted copy.
- **The guard missed build settings.** `Directory.Build.props`, a project file or a
  `.runsettings` file can stop tests from running without touching a test file; verification runs
  the same test command and passes. No risk zone covered build files, so their tier came from the
  AI reviewer, which reads text the agent wrote.
- **Smaller issues.** The commit was pushed on the base branch's tip, not on the commit that was
  verified; the patch was read from git's standard output and error together; a risk zone could
  lower the reviewer's tier; demo mode signed in every request from any machine although it can run
  real agents; planning could exceed `maxRunsPerNight` when two people planned at once and accepted
  past nights; a tick waited for its slowest run before filling free slots; a TeamCity build was
  not cancelled when the run gave up; review diffs with quoted paths were misread; workspaces were
  never removed.

## Decision

1. **Git reads only the repository's own configuration.** `Factory.Core/Secrets/GitIsolation`
   starts every git of the orchestrator and the executors with `GIT_CONFIG_GLOBAL` set to the null
   device, `GIT_CONFIG_NOSYSTEM=1`, no inherited `GIT_CONFIG_*`/`GIT_DIR` variables, no hooks, no
   file system monitor and no replacement objects. Settings a host needs for pushes (proxy, CA) go
   into `Factory:Bitbucket:GitConfig`.
2. **The push token reaches only the remote.** The header is `http.<remote>.extraHeader`,
   redirects are not followed, only `https` (and local paths, for tests) are allowed protocols, and
   every git command of a push has a time limit.
3. **The push uses the verified base.** `ISourceControl.PushBranchAsync` takes the base commit;
   `GitCliPusher` fetches up to `BaseFetchDepth` commits of the base branch and commits on that
   commit, or refuses.
4. **No outbound write carries a factory token.** `OutboundWriter` asks `SecretLeakCheck` before
   every write: the patch, commit message, pull request, comments, sub-tasks and build parameters
   must not contain the value (or its Base64 form) of a guarded secret (the connector tokens and
   the Copilot token). A refusal is audited as a failed write, naming the secret, never its value.
5. **The orchestrator's process is not readable by its account** on Linux
   (`prctl(PR_SET_DUMPABLE, 0)`, `ProcessHardening`), and run reports are never read through a
   symbolic link, on the orchestrator or on a TeamCity agent.
6. **The TeamCity script trusts nothing from an earlier build.** It takes the Copilot token out of
   its environment first and hands it only to the CLI; it rebuilds `.git/config` from the settings
   that describe the repository and removes `.git/info` and the hooks before the first git command;
   the build configuration uses `cleanCheckout = true`. A build the executor stops waiting for, or
   whose run the orchestrator stops, is cancelled through the audited write path and its link is
   revoked.
7. **The guard reads build settings.** Build and test settings files are protected paths
   (`*.runsettings` matches by extension); an added line in a project, props, targets or runsettings
   file that changes which tests run is rejected, one that adds a build command is flagged. Build,
   package and CI files are a high risk zone.
8. **A zone is a floor.** The reviewer may raise a hunk's tier above its zone, never lower it.
9. **Smaller fixes.** Patch collection reads git's standard output only; demo mode signs in only
   requests from this machine; planning is one at a time and refuses past nights and duplicates;
   the scheduler fills a slot as soon as its run ended; workspaces, verification and review
   checkouts are removed once read; review diffs read paths like the guard; the pull request says
   that its test counts come from the test output.

## Alternatives

- **A separate account or container for agent code.** The real boundary (RISK-001, RISK-004,
  RISK-006). It needs hosts and permissions the workshop does not have; every decision above still
  holds once it exists.
- **Keep reading the global git configuration and filter it.** Git has too many keys that run
  commands (filters, drivers, includes, helpers) to list safely.
- **Scan the patch for every kind of secret.** Unbounded; the check covers the factory's own tokens,
  which it knows exactly.

## Consequences

- The factory no longer publishes its own tokens by copying them, and a planted git configuration
  no longer reaches a token. Agent code can still read any file the account can and send it out
  disguised in a patch: that stays RISK-001/RISK-004 until agents run under another account.
- A host that needs git settings for pushes must put them in `Factory:Bitbucket:GitConfig`.
- A run whose base commit has moved more than `BaseFetchDepth` commits fails to push instead of
  pushing unverified code.
- Every AI build on TeamCity starts with a full checkout.
- Run types that change build settings need a human: those files are protected.
