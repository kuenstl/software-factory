# ADR-h9xg: A posted finding counts as acted on when its lines change or a review fix takes it

- **Status:** Accepted
- **Date:** 2026-12-15
- **Requirements:** REQ-007, REQ-035, REQ-nj7d

## Context

The noise rate of REQ-035 counts the findings a person dismissed on the review board. It says
whether the board's triage agrees with the reviewer, not whether a comment the factory posted
changed anything. The workshop's measure for AI review comments is the other one: of the
comments posted, how many led to a fix (station 5). The factory needs it without a new
connection to source control: it has no port that lists a pull request's commits or tells
whether a comment was resolved.

## Decision

- When the review station keeps a finding, it stores the lines around it as the reviewed
  version of the file has them (`ReviewFinding.Snippet`: the finding's line and up to 2 lines
  before and after).
- Each later review of the same pull request (after a review fix, "Run AI review again")
  already reads the pull request's current files. A posted finding whose snippet no longer
  appears in its file, or whose file the pull request no longer changes, is marked acted on
  (`ReviewFinding.ActedOnAt`).
- A posted finding that a review fix run took and pushed (REQ-nj7d) is acted on as well.
- The metrics show "posted comments acted on": acted on ÷ posted. The rest count as ignored so
  far; a pull request that is still open may still act on them.

## Alternatives

- **Read the commits of the pull request and the comment's resolution in source control.** Needs
  new calls in four connectors (Bitbucket, GitHub, their fakes) and differs per system; the
  review already reads the files.
- **Only the commented line.** A fix often changes the lines next to the one a finding names (a
  test case added under a `[Theory]`); 2 lines each side match the reviewer's agreement distance
  (REQ-007).
- **Count a finding as ignored when the pull request is merged or declined.** The factory does
  not follow a pull request after it leaves the board, so the number would never be final.

## Consequences

- Lines that move without changing still count as unchanged: a commit that adds code above a
  finding does not make it acted on. A commit that only reformats the lines does.
- A finding stays not acted on until the pull request is reviewed again; a person's own commit
  on the branch counts at the next review.
- Findings kept before this change have no snippet; only a review fix can make them acted on.
