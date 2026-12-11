# ADR-0063: CI fix runs add a commit to the factory's own pull request

- **Status:** Proposed
- **Date:** 2026-12-11
- **Requirements:** REQ-040, REQ-005, REQ-007, REQ-012, QUAL-004, QUAL-006

## Context

A factory pull request whose CI fails stays red until a person plans a new run. REQ-040 lets the
factory try a bounded number of fixes on its own. Two things stand in the way today:

- **Branches are write-once.** `ISourceControl.PushBranchAsync` creates a branch with one commit
  and refuses a branch that exists. This rule keeps the factory from overwriting anything
  (ADR-0018), so a fix cannot land on the open pull request.
- **The factory does not see CI.** `ISourceControl` has no read for the checks reported on a
  commit. `IBuildServer` knows only the builds the factory itself queued (the AI builds of the
  build-agent executor), not the team's CI.

## Decision

1. **Append, never overwrite.** `ISourceControl` gets a second write: add one commit to an
   existing branch, with an expected head. Both connectors push it as a fast-forward. The
   orchestrator passes the commit it last pushed to that branch as the expected head. If the
   server's head differs (a person pushed, or anything else changed the branch), the write is
   refused and nothing is pushed. A force push is never used. Creating a branch keeps refusing a
   branch that exists. Both writes go through `OutboundWriter` (`scm.push`).
2. **Only the factory's own pull requests.** The append is allowed only on branches the factory
   created (`factory/<ticket>-<run>`), for a pull request a run opened.
3. **CI is read from source control.** The CI result of a commit is read through `ISourceControl`
   (GitHub check runs and commit status; Bitbucket Data Center build status), because every CI
   system the teams use reports there, whatever build server runs it. `IBuildServer` stays the
   port for the factory's own AI builds.
4. **CI output is untrusted.** Check names, summaries, annotations and any log are written by code
   the agent changed. They enter the fix run's prompt only as delimited data, cut to a size limit
   (QUAL-004), and never decide anything on the orchestrator's side except "failed" or "passed".
5. **The usual gates apply.** A fix run is a run: patch guard with the original run type's
   protected paths, verification on a clean checkout of the pull request's head, token leak
   check, budgets and slots.

## Alternatives

- **A new branch and pull request per fix.** This keeps branches write-once, but every attempt
  gives reviewers a new pull request and loses the discussion on the old one.
- **Read CI from `IBuildServer`.** This covers only TeamCity or GitHub Actions as configured, not
  the checks a team runs elsewhere, and it does not know which build belongs to a pull request.
- **A person starts every fix.** Simpler and safer, but the red pull request waits for a person,
  which is what REQ-040 is meant to avoid. The attempt cap and the Needs-you page keep a person in
  the loop when the factory cannot fix it.

## Consequences

- ADR-0018's "an existing branch is never overwritten" still holds; appending is a narrow
  exception, guarded by the expected head.
- A pull request can now change after its first review; the review runs again after each fix
  (REQ-007 AC11), and the pull request's comments say which commit came from which fix run.
- Each connector needs new calls (an expected-head push and the CI result of a commit), each with
  recorded-response tests and API notes, and the fakes need to report checks.
- CI output becomes a new path for untrusted text into prompts; the patch guard, not the prompt,
  is what keeps a fix from switching a check off.
