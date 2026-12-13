## REQ-4gb8: The agent's reason for each changed file

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** On the review board the only AI text is the reviewers' findings; nothing says why the implementing agent touched a file. A reviewer reads an unfamiliar change faster with the author's intent beside it, the way a human author's PR description explains each file. The reviewer passes must still not see it (REQ-007 AC10), so the note is for the person only.
- **Gherkin:** `Acceptance/Features/AgentChangeNotes.feature`
- **Tests:** `Runs/ChangeNotesTests`, `Executors/RunReportFileTests`, `Executors/FakeExecutorTests`, Vitest `ui/src/lib/review-notes.test.ts`
- **Implementation:** `Factory.Core/Execution/ExecutionResult.cs`, `Factory.Core/Runs/ChangeNotes.cs`, `Factory.Core/Domain/RunResult.cs`, `Factory.Executors/Copilot/RunReportFile.cs`, `Factory.Executors/Fake/FakeExecutor.cs`, `Factory.Web/Hosting/NightRunner.cs`, `Factory.Web/Hosting/ReviewService.cs`, `Factory.Web/Api/ApiContracts.cs`, `ui/src/lib/review-notes.ts`, `ui/src/routes/review/[id]/+page.svelte`

### User story

As a reviewer, I want to read why the agent changed each file next to its diff, so that I understand the intent of a factory pull request before I judge its lines.

### Acceptance criteria

1. The run protocol every executor appends to the prompt asks the agent for a `## Changes` section in its run report: one bullet per file it changed, `` - `path`: why `` (the path in backticks, or plain, then a colon and the reason).
2. The factory keeps at most one note per file, and only for files the run's patch adds, changes, deletes or renames (either path of a rename); a note for any other path is dropped. A note is cut to 500 characters (marked with "…"), at most 200 notes are kept, and an empty reason is dropped.
3. The review board shows each file's notes under the file's head as plain text, labelled as the agent's own account with the run that wrote it ("Agent's note, run 7"; a review fix run of REQ-nj7d: "Agent's note, fix run 9"). Names in backticks show as code, syntax highlighted in the file's language (REQ-026 AC9). A changed file without a note shows no note.
4. The pull request description lists the notes under `### Changes` (REQ-005 AC6).
5. The reviewer passes never get the notes: REQ-007 AC10 holds. The notes are text the agent wrote and are shown as text only (REQ-020 AC3, QUAL-004).
6. The API gives each board entry's notes with their path, reason, run and whether the run is a review fix run (REQ-019).
7. In demo mode the FakeExecutor's canned results carry notes, so the board shows them without an agent (QUAL-003).

### Out of scope

- Notes per hunk: hunks are cut by the factory after the run, the agent cannot name them.
- Checking that a note is true. The note is the agent's claim; the reviewers and the person judge the code.

### Open questions

- None.
