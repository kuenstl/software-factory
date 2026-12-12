## REQ-040: Automatic CI fix runs

- **Status:** Proposed
- **Milestone:** 10
- **Rationale:** A pull request with a failing CI is not reviewable. The factory verifies a patch with the test command on a clean checkout before it opens the pull request, but the team's CI checks more (other platforms, analyzers, integration tests). When CI fails on something verification did not cover, the factory should try a bounded number of fixes before a person has to look (ADR-0063).
- **Gherkin:** —
- **Tests:** —
- **Implementation:** —

### User story

As a team, I want the factory to try fixing a failing CI on its own pull requests a limited number of times, so that reviewers get green pull requests and only look at the ones the factory could not fix.

### Acceptance criteria

1. A run type in `run-types.yaml` may set `ciFix` with `maxAttempts` from 1 to 3; without it the factory never starts a CI fix run for that run type's pull requests. `ciFix` on a run type below autonomy `pull-request` (REQ-024), or `maxAttempts` outside 1 to 3, is a configuration problem.
2. For each open pull request that a run of such a run type opened, the orchestrator reads the CI result of the pull request's head commit through `ISourceControl` at each scheduler tick (REQ-004): every check or build status reported on that commit, each with its name, state, summary and link. While a check is pending, the factory waits. A merged or declined pull request is no longer watched.
3. When a check on the head commit has failed and attempts remain, the orchestrator plans one `fix-ci` run (prompt `prompts/fix-ci/v1.md`) for the same ticket and pull request. It starts like any planned run, within the slots and budgets of REQ-004, and counts toward `maxRunsPerNight`. Its bundle holds the approved spec and plan, the pull request's diff, and the failed checks' names, summaries and annotations. The CI output enters the prompt only as delimited untrusted data (QUAL-004), cut to a configured size.
4. The fix run's workspace and verification checkout are the pull request's head commit. The patch guard (REQ-012) applies with the protected paths of the run type that opened the pull request; CI and build configuration stay protected, so a fix cannot switch a check off. Verification runs the test command and the hidden scenarios as for any run (REQ-013).
5. A verified patch is pushed as one commit whose parent is the pull request's head commit the run started from. The push happens only while the branch's head on the server is still the commit the factory last pushed to it. Otherwise nothing is pushed and the run ends `Blocked` ("the branch changed"). The factory never force-pushes and never adds to a branch that has a commit it did not push (ADR-0063). The push goes through the single audited outbound write path (`scm.push`, QUAL-006) and the token leak check (REQ-005 AC9).
6. After the push, the factory comments on the pull request with the fix run's report (the failed checks, the cause, the change, the tests), and the risk-based review runs again (REQ-007 AC11).
7. No further fix run starts for a pull request once:
   - its attempts are used up;
   - a fix run failed, was rejected or was blocked;
   - or the agent reported the failure as not fixable in the code (for example a CI infrastructure failure, an expired secret, a check that is also red on the base branch).

   The pull request then appears on the Needs-you page (REQ-016) with the reason, and the ticket gets one comment naming it.
8. The Implementation page (REQ-006) lists fix runs under their pull request with the attempt number ("CI fix 1 of 2") and the checks they addressed. Fix runs count as rework in the metrics (REQ-035).
9. A new commit by the factory restarts the watch: its CI result is read again, and a new failure uses the next attempt.
10. Demo mode: the in-memory source control reports a failing check on the head commit of one demo pull request, and the FakeExecutor has a canned fix patch for it. The whole loop runs without customer systems (QUAL-003).
11. Every CI status call on GitHub and Bitbucket has a recorded-response test and is listed in `docs/api-notes/` with a link to its documentation; anything not checked against a live system is marked unverified.

### Business rules

- Only pull requests the factory opened are watched; their branch is `factory/<ticket>-<run>`, and the factory knows the commit it last pushed.
- A check that has failed and is reported again for the same head commit does not start a second fix run.
- Attempts count per pull request, not per check.

### Out of scope

- Merging. The framework never auto-merges.
- Fixing pull requests the factory did not open, or CI on the base branch.
- Fixing accepted review findings: a person starts those from the review board (REQ-nj7d).
- Re-running a flaky check without a change.
- Changing CI or build configuration to make a check pass.

### Open questions

- The exact endpoints for the CI result of a commit: on GitHub, check runs and the combined commit status for a ref; on Bitbucket Data Center, the build status of a commit. They must be verified against the official documentation (AGENTS.md rule 2).
- Bitbucket's build status carries only a key, a state, a name and a link, not a log. Should the factory read the failing build's log through `IBuildServer` when the build runs on the configured build server (TeamCity or GitHub Actions)?
- How does the factory tell that a check is also red on the base branch: should it read the base commit's CI result itself, or leave that to the agent's report?
