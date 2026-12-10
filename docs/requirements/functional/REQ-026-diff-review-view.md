## REQ-026: Diff review view on the review board

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** A reviewer reads a factory pull request faster when the findings sit next to the lines they are about and the board can be worked from the keyboard, the way review-first diff viewers for agent-written changes do it (ADR-0026). It refines the review board of REQ-007 AC5 in the Svelte UI (REQ-020).

### User story

As a reviewer, I want each hunk shown as a readable diff with the findings at their lines, a file list and keyboard shortcuts, so that I work through a factory pull request quickly and miss nothing.

### Acceptance criteria

1. Each hunk on the review board shows its diff with the old and the new line number of every line, added and removed lines marked with `+` and `-` as well as colour, and the words that changed within a changed line highlighted.
2. The diff is shown unified or side by side (removed lines left, added lines right); the reviewer switches between the two and the board keeps the choice in the browser.
3. A kept finding is shown below the line of the new file it names, with its severity, reason, category and its Accept and Dismiss buttons. A finding whose line is not in the hunk's diff is shown above the hunk's lines with its line number. A hunk without a readable `@@` header is shown as it came, as text.
4. A file list beside the hunks names every file of the pull request with its highest tier and its number of open findings; choosing a file goes to its first hunk.
5. Keyboard shortcuts, listed on the page: `j` and `k` go to the next and previous hunk, `n` to the next open finding, `a` and `d` accept or dismiss the current finding and go on to the next open one, `r` marks the current hunk reviewed, `u` switches between unified and side by side. Findings of a hunk marked reviewed are skipped. Shortcuts do nothing while a text field has the focus.
6. A hunk can be marked reviewed: it folds to its head and the pull request's title shows how many of its hunks are reviewed. The marks are kept in the browser, per pull request and hunk, and a new review of the pull request clears them.
7. The API gives each hunk's diff with its line numbers (`@@ -old +new @@`) and every kept finding of a review names a line of the new file inside its hunk, so the board can place it (REQ-019).
8. The diff, the context and the spec section are shown as text only (REQ-020 AC3, QUAL-004).
9. Diff lines and the hunk's context are syntax highlighted by the file's extension, and the spec section as Markdown with its Gherkin step words: keywords, type names, strings, numbers, comments, keys (YAML, JSON, XML attributes) and XML tags, for C#, TypeScript and JavaScript, Java, Kotlin, Go, Python, shell, PowerShell, YAML, JSON, XML (`.csproj`, `.props`, `.targets` and the like), Markdown (`.md`) and Gherkin (`.feature`: comments, `@tags`, step words). Step words count only at the start of a line or after a list marker, so prose that starts a sentence with "And" is not coloured. A block comment carries over to the following lines of the same side of the diff. A file of another type stays plain. Every colour keeps a contrast of at least 4.5:1 on every line background in both themes.
10. The open pull requests of one ticket (the runs of an A/B pair, REQ-006) are shown together under the ticket key, with a comparison that names each run's pull request, prompt version, open findings and hunks, and how many of its hunks are the same as in a run shown above it; a link leads to the comparison in the morning report of the runs' night. The API names each pull request's ticket, prompt version and night (REQ-019); a pull request whose run is not known stands alone.
11. A hunk with the same file and diff as a hunk of a run of the same ticket shown above it, and without findings of its own, is folded to its head and names that pull request; the reviewer can show it, and the choice holds until the pull request is reviewed again. A decision never folds a hunk.
12. Posting comes after the decisions: below a pull request's hunks the board says what is left to decide, and once findings are accepted the post button stays in view while the pull request is on screen. A decided finding shows its state as a word next to its buttons: "Will be posted" or "Dismissed".
13. Each hunk names its tier as a word ("High" with the red dot of a problem state) and its signals as plain text. The context and spec section of a hunk with an open spec-deviation finding starts open; a decision does not close it. The file list names each file first and its folder below. On a narrow screen unified diff lines wrap instead of running off the edge.

### Out of scope

- Reviewed marks shared between reviewers or kept on the server.
- Writing a new comment on a line: the board posts only the reviewers' kept findings (REQ-007 AC12).

### Open questions

- None.
