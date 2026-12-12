# ADR-wkm7: Review fixes add one commit to the pull request's branch

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-nj7d, REQ-007, REQ-005, QUAL-006

## Context

A reviewer who accepts findings on the review board wants them fixed (REQ-nj7d). Until now a
push always created a new branch (`ISourceControl.PushBranchAsync` refuses an existing one) and
every run started from the base branch's head. A fix has to change the pull request the reviewer
is looking at, so it must start from that pull request's head and add to its branch.

Demo mode has no git remote: the in-memory source control keeps a patch per branch, and the demo
source mirror only knows the base branch.

## Decision

- A review fix is a run of the run type `reviewFixRunType` names, linked to the run that opened
  the pull request (`Run.FixOfRunId`). A person starts it from the post bar.
- Its source is the pull request's branch, read through the source mirror
  (`ISourceMirror.RefreshAsync(branch)`), so the executor's workspace, the verification and the
  patch all start from the pull request's head commit. The build-agent executor checks out that
  commit on that branch, like any other.
- The verified patch is pushed with a new port method, `ISourceControl.PushCommitAsync(repo,
  branch, expectedHead, patch, message)`: one commit whose parent is `expectedHead`, pushed only
  while the branch is still there. `GitCliPusher` fetches the branch, compares its head with
  `expectedHead`, applies the patch, commits and pushes without force: a branch that moved in the
  meantime makes the push non-fast-forward, and the server refuses it. The write goes through
  `OutboundWriter` as `scm.push`.
- The head the fix builds on is read when a person presses the button and stored with the run
  (`Run.FixHeadCommit`). The run checks it again when it starts and fails ("the branch changed")
  if the branch moved; the push then uses it as `expectedHead`.
- In demo mode `InMemoryBitbucket` keeps a branch's commits as a list of patches. The demo
  source mirror builds a factory branch from them (`git apply` and a commit each) when it is
  asked for it, and gives the in-memory source control the branch's combined diff against the
  base commit (`git diff`), which a pull request with more than one commit needs.

## Alternatives

- A new branch and a new pull request per fix: the reviewer would lose the review, the viewed
  marks and the conversation, and the old pull request would have to be declined.
- Starting from the base commit with the pull request's patch applied: needs a commit no remote
  has, so the build-agent executor could not check it out.
- `--force-with-lease`: not needed for a fast-forward push, and the rule is "never force".

## Consequences

- The factory now writes to a branch it already pushed. It only ever does so on top of the head
  it read, so a person's commit on the branch is never overwritten; the fix run fails instead.
- `ISourceControl` has one more outbound write, with a contract test for each implementation.
- REQ-040 (CI fix runs) can use the same push.
