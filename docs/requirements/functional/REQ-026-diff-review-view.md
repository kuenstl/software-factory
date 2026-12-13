## REQ-026: Diff review view on the review board

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** A reviewer reads a factory pull request faster when the findings sit next to the lines they are about and the board can be worked from the keyboard, the way review-first diff viewers for agent-written changes do it (ADR-0026). It refines the review board of REQ-007 AC5 in the Svelte UI (REQ-020).
- **Gherkin:** `Acceptance/Features/ReviewDiffView.feature`
- **Tests:** Vitest in `ui/src/lib/diff.test.ts`, `ui/src/lib/syntax.test.ts`, `ui/src/lib/review-marks.test.ts`, `ui/src/lib/review-nav.test.ts`, `ui/src/lib/review-groups.test.ts`, `ui/src/lib/review-select.test.ts`; Playwright in `ui/e2e/demo-day.spec.ts`, `ui/e2e/review-pages.spec.ts`
- **Implementation:** `ui/src/lib/diff.ts`, `ui/src/lib/syntax.ts`, `ui/src/lib/review-marks.ts`, `ui/src/lib/review-nav.ts`, `ui/src/lib/review-groups.ts`, `ui/src/lib/review-select.ts`, `src/Factory.Web/Hosting/ReviewService.cs`, `src/Factory.Web/Api/ApiContracts.cs`, `ui/src/lib/components/DiffView.svelte`, `ui/src/lib/components/CodeBlock.svelte`, `ui/src/routes/review/+page.svelte`, `ui/src/routes/review/[id]/+page.svelte`, `ui/src/lib/components/FindingRow.svelte`

### User story

As a reviewer, I want each hunk shown as a readable diff with the findings at their lines, a file list and keyboard shortcuts, so that I work through a factory pull request quickly and miss nothing.

### Acceptance criteria

1. Each hunk on the review board shows its diff without line numbers (ADR-pr4m), added and removed lines marked with `+` and `-` as well as colour, and the words that changed within a changed line highlighted.
2. The diff is shown unified or side by side (removed lines left, added lines right); the reviewer switches between the two with one toggle button, "Side by side", pressed while the diff is side by side, and the board keeps the choice in the browser.
3. A kept finding is shown below the line of the new file it names, as a callout that stands apart from the diff lines: its severity as a dot and a word (a red dot for Critical and Major), its category above its reason, its state as a dot and a word ("Open", "Will be posted", "Posted", "Dismissed") and its Accept and Dismiss buttons; an open Critical or Major finding is tinted red, an accepted or posted one green, a dismissed one fades. A finding whose line is not in the hunk's diff is shown above the hunk's lines with its line number. A hunk without a readable `@@` header is shown as it came, as text.
4. A file tree left of the hunks names every file of the pull request under its folder, with a dot for whether it is viewed (hollow: not viewed, green: viewed), its highest tier and its number of open findings; a folder folds, and choosing a file goes to it and marks it as the current file. The hunks are shown under one head per file, folder by folder: files with findings (open or decided, so a decision moves no file) first, then the other files, then test files (ADR-pr4m); within each of these, folders in the order of their riskiest file, the files of a folder in the order of each file's riskiest hunk.
5. Keyboard shortcuts, listed on the page: `j` and `k` go to the next and previous file, `n` to the next open finding, `a` and `d` accept or dismiss the current finding and go on to the next open one, `r` marks the current file viewed, `u` switches between unified and side by side. Findings of a viewed file are skipped. Shortcuts do nothing while a text field has the focus.
6. A file can be marked viewed with a "Viewed" checkbox in its head: its hunks fold to the file's head and the pull request's title shows how many of its files are viewed. The marks are kept in the browser, per pull request and file, and a new review of the pull request clears them.
7. The API gives each hunk's diff with its line numbers (`@@ -old +new @@`) and every kept finding of a review names a line of the new file inside its hunk, so the board can place it (REQ-019).
8. The diff, the context and the spec section are shown as text only (REQ-020 AC3, QUAL-004).
9. Diff lines and the hunk's context are syntax highlighted by the file's extension, and the spec section as Markdown with its Gherkin step words: keywords, type names, strings, numbers, comments, keys (YAML, JSON, XML attributes) and XML tags, for C#, TypeScript and JavaScript, Java, Kotlin, Go, Python, shell, PowerShell, YAML, JSON, XML (`.csproj`, `.props`, `.targets` and the like), Markdown (`.md`) and Gherkin (`.feature`: comments, `@tags`, step words). Step words count only at the start of a line or after a list marker, so prose that starts a sentence with "And" is not coloured. A block comment carries over to the following lines of the same side of the diff. A file of another type stays plain. Every colour keeps a contrast of at least 4.5:1 on every line background in both themes.
10. The open pull requests of one ticket (the runs of an A/B pair, REQ-006) are listed together under the ticket key in the pull request list (AC14), with a comparison that names each run's pull request, prompt version, open findings and hunks, and how many of its hunks are the same as in a run shown above it; a link leads to the A/B comparisons on the metrics page (REQ-035). The API names each pull request's ticket, prompt version and night (REQ-019); a pull request whose run is not known stands alone.
11. A hunk with the same file and diff as a hunk of a run of the same ticket listed above it, and without findings of its own, is folded to its head and names that pull request; the reviewer can show it, and the choice holds until the pull request is reviewed again. A decision never folds a hunk.
12. Posting comes after the decisions: below a pull request's hunks the board says what is left to decide, and once findings are accepted the post button stays in view while the pull request is on screen. A decided finding shows its state as a word next to its buttons: "Will be posted" or "Dismissed" ("Fix pushed in run N" once a review fix took it, REQ-nj7d). Next to the post button the board offers "Fix N accepted findings" and the state of the latest review fix run (REQ-nj7d).
13. Each hunk names its tier as a word ("High" with the red dot of a problem state) and its signals as plain text. The context and spec section of a hunk with an open spec-deviation finding starts open; a decision does not close it. The file tree names each folder once and the file names under it. On a narrow screen unified diff lines wrap instead of running off the edge.
14. The review list (`/review`) names every open factory pull request across the page's width, the runs of one ticket together, each with its branches, its open findings and how many of its files are viewed; choosing one opens its own page (`/review/<id>`, ADR-jy5y). That page shows the one pull request over the full width with its file tree in a rail on the left, a breadcrumb back to the list and links to the previous and next pull request in the list's order. Older addresses (`/review?pr=<id>`, `/review#pr-<id>`) open the pull request's page; a pull request that is no longer open shows a page that says so.
15. The action that runs the AI review reads "Run AI review", or "Run AI review again" once the pull request has a review. The page says where findings come from: two independent AI reviewer passes, of which only the findings both agree on are kept; the reviewer accepts or dismisses each one and only accepted findings are posted.

### Out of scope

- Reviewed marks shared between reviewers or kept on the server.
- Writing a new comment on a line: the board posts only the reviewers' kept findings (REQ-007 AC12).

### Open questions

- None.
