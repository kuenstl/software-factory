## REQ-s7r2: Pull requests checked against the current main

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** A factory pull request sits on the base commit it was verified on (REQ-005 AC1), not on the base branch's tip. While it waits for review, main moves on, and about one agent pull request in three conflicts with main (workshop slide "Why agent PRs collide"). The reviewer should see before reading the diff whether the pull request still merges, and the check needs no agent: git answers it from the local source mirror.
- **Gherkin:** `Acceptance/Features/MainCheck.feature`
- **Tests:** `Review/MainCheckTests`, `Verification/GitMainCheckTests`, Vitest `ui/src/lib/main-check.test.ts`
- **Implementation:** `Factory.Core/Review/MainCheck.cs`, `Factory.Executors/Verification/GitMainCheck.cs`, `Factory.Web/Hosting/ReviewService.cs` (`CheckMainAsync`), `Factory.Web/Api/ReviewEndpoints.cs`, `Factory.Web/Api/ApiContracts.cs` (`MainCheckDto`), `ui/src/lib/main-check.ts`, `ui/src/routes/review/+page.svelte`

### User story

As a reviewer, I want the review board to say whether a factory pull request is behind main and whether it still merges cleanly, so that I do not spend a review on a pull request that has to be run again on the current main.

### Acceptance criteria

1. When a pull request is chosen on the review board, the board checks it against the current head of the base branch and shows the result under the pull request's title, without a button.
2. The check refreshes the local source mirror (REQ-021), clones it, applies the pull request's diff to the base commit of the run that opened it (the mirror's head when the factory has no run of it), commits the result there and asks git whether that commit merges with the base branch's head (`git merge-tree --write-tree`). Nothing is pushed, and nothing is written to Bitbucket, GitHub or the mirror's branches.
3. The result is one of four: **up to date** (the base commit is the base branch's head), **behind, merges cleanly** (N commits behind, no conflict), **behind, conflicts** (N commits behind, with the files that conflict), or **not checked** (with the reason, for example the diff does not apply to its base commit).
4. For a pull request with conflicts the board says that "Run again" on the run's page (REQ-003 AC11) starts a new run on the current main.
5. The check is available as JSON at `GET /api/review/pull-requests/{id}/main` (REQ-019); a pull request that is not an open factory pull request answers 404.

### Business rules

- Git runs with the factory's git isolation (no global configuration, no hooks), as for the review's patched files (REQ-007 AC8). The commit is made with a fixed factory identity and is removed with the clone.
- The check answers what git can see: a conflict in text. A change that merges cleanly but breaks with main's new code is the tests' job after a new run.

### Out of scope

- Rebasing or updating the pull request's branch; the factory never force-pushes, and a run is not resumed (REQ-003 business rules).
- A merge queue: it belongs to Bitbucket or GitHub.

### Open questions

- None.
