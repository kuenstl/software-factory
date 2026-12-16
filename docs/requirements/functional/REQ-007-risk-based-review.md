## REQ-007: Risk-based review and review board

- **Status:** Implemented
- **Milestone:** 7
- **Rationale:** Reviewers must spend their attention where the risk is.
- **Gherkin:** `Acceptance/Features/ReviewBoard.feature`
- **Tests:** `Review/ReviewRulesTests` (zone floor, diff paths, confidence), `Review/DiffHunksTests` (comment anchors), `Review/CodeContextTests`, `Review/ReviewersTests` (confidence), `Review/AutoPostTests`, `Review/ReviewServiceTests`, `Review/FindingOutcomeTests`, `Verification/GitPatchedFilesTests`, `Web/WebApiNightTests`, Vitest `ui/src/lib/review-confidence.test.ts`
- **Implementation:** `Factory.Core/Review/*` (`FindingOutcome.cs`), `Factory.Core/Domain/PullRequestReview.cs`, `Factory.Core/Domain/ReviewFinding.cs`, `factory/review/skills/*.md`, `Factory.Executors/Fake/DemoHunkReviewer.cs`, `Factory.Executors/Copilot/CopilotHunkReviewer.cs`, `Factory.Executors/Verification/GitPatchedFiles.cs`, `Factory.Web/Hosting/ReviewService.cs`, `ui/src/routes/review/*`

### User story

As a reviewer, I want factory pull requests split into hunks sorted by risk with agreed findings, so that I review the risky parts first.

### Acceptance criteria

1. The review engine fetches the diff from Bitbucket and splits it into hunks with the surrounding function or method.
2. Each hunk gets a tier from `factory/risk-zones.yaml` first, then from an AI classification (bug risk, missing tests, spec deviation); the zone's tier is the least the hunk gets: the reviewer may raise it, never lower it (ADR-0018). Change size and test changes are additional signals.
3. A fresh-context reviewer session that never saw the implementation reviews each hunk with its context, the matching spec section and the acceptance criteria.
4. A second independent pass (different model or reordered prompt) runs; only findings both passes agree on are kept.
5. The review board lists open factory pull requests, hunks sorted by risk, and findings the user can accept or dismiss.
6. Posting is a separate explicit action: one Bitbucket comment per kept finding, anchored to the line, with severity and reason (optionally auto-post per tier).
7. Tiers are advisory; merge policy is enforced by Bitbucket merge checks. Never auto-merge.
8. The surrounding function or method is taken from the pull request's new file version: the orchestrator applies the diff to a clean clone of the local source mirror at the run's base commit. For C# the enclosing member is found by its declaration and braces; otherwise, and when nothing encloses the hunk, the context is the hunk with 5 lines around it. A file is never read through a symbolic link, so a patch cannot show the reviewer a file of the orchestrator.
9. The matching spec section is the rule section of the approved spec that shares the most words with the hunk and its context; when no rule shares a word, the whole Rules section.
10. Each pass is a new reviewer session that gets only the hunk, its context, the spec section, the acceptance criteria and the reviewer instructions (`factory/review/reviewer.md` and `factory/review/skills/*.md`); never the run report, the trajectory or the pull request description. The second pass gets the same data in a different order and, when configured, a different model.
11. The review runs after the pull request is opened (REQ-005 AC4) and again on "Run AI review again" (REQ-026 AC15). A new review replaces the open findings of the pull request; accepted, dismissed and posted findings stay.
12. "Post accepted findings" posts every accepted finding not yet posted as one line comment `<Severity>: <reason>` with the tier and category, through the audited outbound write path on behalf of the user, and marks it posted. The comment is anchored on the line as the pull request's current diff shows it: an added line, or an unchanged context line (Bitbucket `lineType` `ADDED` or `CONTEXT`). A finding on a line the diff does not show, which source control would refuse as an anchor, is posted as a general comment that starts with the file and the line. Next to it, the board can start a review fix of the accepted findings (REQ-nj7d).
13. `autoPost` in `risk-zones.yaml` lists tiers whose kept findings are posted right after the review, by `factory`. It is empty by default.
14. Each finding carries the reviewer's confidence (high, medium or low). The review board hides open low-confidence findings by default and says how many it hides; one switch shows them. The review skills include security (`factory/review/skills/security.md`) and performance (`performance.md`) next to C#.
15. **What happened after posting.** A kept finding stores the lines around it as the reviewed version of its file has them: its line and up to 2 lines before and after. When the pull request is reviewed again, a posted finding whose lines no longer appear in its file, or whose file the pull request no longer changes, is marked acted on with the time of that review. A file the pull request still changes but the review could not read (for example one reached through a link) says nothing about its findings. A posted finding a review fix run took and pushed (REQ-nj7d) counts as acted on too (ADR-h9xg). The API names, per finding, whether it was acted on (REQ-019); the metrics count them (REQ-035 AC10).

### Business rules

- A hunk's tier is the tier of the first risk zone its file matches, or the reviewer's tier when that is higher (shown as raised by the reviewer). When no zone matches, the reviewer's classification decides; without either, a hunk of more than 40 changed lines is medium, any other low.
- Build, package and CI files (`*.csproj`, `*.props`, `*.targets`, `*.runsettings`, `nuget.config`, `global.json`, `.teamcity/`, `.github/`) are a high zone in the demo configuration.
- Review diffs are read like the patch guard reads them: git's quoted paths and paths with spaces name the right file.
- Change size (changed lines) and test changes ("changes tests", or "no test changed in this pull request" for production code) are shown as signals and order hunks within a tier.
- Hunks are sorted by tier (high first), then by kept findings, then by changed lines, then by path.
- A review that could not read the pull request's files (the patch did not apply) marks nothing as acted on.
- Two findings agree when both passes report them on the same file within 2 lines of each other. The kept finding has the lower of the two severities, the lower of the two confidences, and the first pass's reason and category. A reviewer answer without a confidence counts as medium. A finding only one pass reports is dropped and counted.
- The reviewer's classification categories are bug risk, missing tests and spec deviation. The reviewer's tier of a hunk is the higher of the two passes' tiers; its categories are those of the kept findings plus those both passes named.

### Out of scope

- Auto-merge.
- Enforcing merge policy in the framework.

### Open questions

- None.
