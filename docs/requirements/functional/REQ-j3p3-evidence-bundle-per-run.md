## REQ-j3p3: Evidence bundle per run

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** What a run was given, what it produced, how the factory checked it and who acted on it are kept in separate places today: the context bundle on disk (REQ-011), the patch, run report, test output and gate results in the database (REQ-005, REQ-006, REQ-013), the trajectory in its own file (REQ-006), and the audit log (REQ-009). Only the context bundle is sealed with a SHA-256. When a reviewer, an auditor or a team after an incident asks "why did the factory open this pull request, and can we trust what it says?", someone has to collect these by hand from the database and the data directory, and nothing shows they were not changed afterwards. One sealed, downloadable file per run answers that question, and it makes PRODUCT.md principle 4 ("versions, commits and bundles are visible where decisions are made") hold for a run's output as well as its input (ADR-gs3c).
- **Gherkin:** `Acceptance/Features/EvidenceBundle.feature`
- **Tests:** `Evidence/EvidenceContentsTests`, `Evidence/EvidenceStoreTests`, `Web/EvidenceWriterTests`, Vitest `ui/src/lib/evidence.test.ts` and `ui/src/lib/api.test.ts`, Playwright `ui/e2e/demo-day.spec.ts` (`Evidence_…`)
- **Implementation:** `Factory.Core/Evidence/*`, `Factory.Core/Domain/Run.cs`, `Factory.Persistence/Migrations/*_EvidenceBundle.cs`, `Factory.Web/Hosting/EvidenceWriter.cs`, `Factory.Web/Hosting/NightRunner.cs`, `Factory.Web/Api/RunEndpoints.cs`, `Factory.Web/Api/ApiContracts.cs`, `ui/src/lib/evidence.ts`, `ui/src/lib/components/EvidenceSection.svelte`, `ui/src/routes/implementation/[id]/+page.svelte`, `ui/src/routes/review/[id]/+page.svelte`

### User story

As a reviewer or auditor of a factory pull request, I want to download one sealed file per run that holds what the agent was given, what it produced, how the factory verified it and who approved and published it, so that I can check the run later without access to the factory's database, and see if anything in it was changed after the run.

### Acceptance criteria

1. When a run ends (succeeded, failed, rejected by the patch guard, timed out or stopped), right after its end is stored and audited, the factory writes its evidence bundle. Once the run's end is stored, the factory shutting down neither stops the bundle being written nor changes the run's stored end: a run that succeeded keeps its result and pull request. The bundle is a zip `run-<id>-evidence.zip` holding
   - `context/`: the run's context bundle zip unchanged (REQ-011), with its recorded SHA-256;
   - `result/patch.diff`, `result/run-report.md` (summary, steps, open questions and the agent's change notes, REQ-4gb8), `result/trajectory.jsonl` (REQ-006) and `result/usage.json` (token usage and model, REQ-005 AC10);
   - `verification/verification.json`: the base commit, the test command, tests passed and failed (the executor's and the factory's), the hidden scenario counts and the failed scenarios as the run page shows them, the mutation result (REQ-bgg8), the patch guard findings (REQ-012), the unplanned files (REQ-006 AC8) and the failure category; `verification/test-output.txt` (the stored tail, REQ-006); and, for a run with critic rounds or escalations (REQ-mj26), `verification/critic-rounds.json`: each round's number, kept findings, findings sent to fix, outcome and agent notes, and each escalation's file, line, category, finding and why a person must decide it (untrusted text, so not in `verification.json`);
   - `audit.jsonl`: every audit entry (REQ-009) up to that moment whose target is `run <id>`, the run's ticket key (refinement, plan, Jira comments), `<repo> <branch>` of the run's branch (push, pull request) or `<repo> #<pull request>` of its pull request, oldest first, with id, time, actor, action, target and details (ADR-gs3c);
   - `outbound.json`: the pushed branch, the pull request id and the Jira and Bitbucket comments the run's outbound writes sent, as the audit log records them;
   - `manifest.json`: the run id, ticket key, run type, executor, prompt version, the commit of `factory/`, the factory's version, the time it was written, and the path, size and SHA-256 of every other file in the zip.
2. Next to the zip the factory stores `run-<id>-evidence.zip.sha256` and records the zip's SHA-256 on the run and in the audit log (`evidence.write`, target `run <id>`). The bundle is written once; writing it again is refused, as for the context bundle (REQ-011 business rules). Files of a bundle whose write stopped before the run recorded its SHA-256 (the factory stopped in between) are not the run's bundle: the next write moves them aside as `run-<id>-evidence.zip.unrecorded-<time>` (and its `.sha256`), audits it (`evidence.unrecorded`) and writes the bundle.
3. A file the run did not produce (no trajectory, no pull request, verification that did not run) is left out and listed in `manifest.json` as missing, with the reason; the bundle is still written.
4. The evidence bundle never contains a token or secret: before it is stored, every file is checked with the secret leak check (QUAL-005, ADR-0018). A bundle that fails the check is not stored; the run shows why, and the failure is audited (`evidence.refused`). A bundle that cannot be written for another reason (the disk, the folder's permissions) is refused with one fixed sentence; the cause, which names folders and accounts of the machine, is in the factory's log only.
5. The evidence bundle never contains the text of a hidden acceptance scenario that the run page does not already show: only scenario names, counts and failure messages as REQ-013 shows them.
6. The run page (REQ-006) has an "Evidence" section after "Checks" (after "How it stopped" when the run has no checks), in a panel like the page's other sections (DESIGN.md). It shows the evidence bundle's full SHA-256 in mono, selectable as one line, the time it was written, its size, and a "Download evidence" button (a default button, not the primary one). The download needs a signed-in user (QUAL-010, REQ-019), is served as `application/zip` named `run-<id>-evidence.zip` with `Cache-Control: no-store`, and every download is audited (`evidence.download`, target `run <id>`). Because the download and the check of AC7 write the audit log, they need the `X-Factory-Request` header like a write (REQ-019): a link or an image on another site cannot record a download in a person's name. Files listed as missing in the manifest (AC3) are named under the hash with their reason, as plain text.
7. The factory checks a stored evidence bundle when the run page opens and when the person presses "Check again": the zip against its recorded SHA-256, and every file against `manifest.json`. The section shows the result beside the hash: "Intact" with the check's time, or, in Problem Red, "Changed after it was written" and the files that do not match. A check never changes the bundle; a failed check is audited (`evidence.mismatch`, target `run <id>`). The API gives the same result (REQ-019).
8. Withdrawn (ADR-gs3c): the bundle holds the run's pull request, so it is written after the description is sent and its SHA-256 cannot be in it. The `evidence.write` audit entry is the record of the hash outside the bundle.
9. The evidence bundle is stored beside the context bundles, under `<work directory>/evidence/` (`<DataDirectory>/demo/evidence/` in demo mode, ADR-0064), as `run-<id>-evidence.zip` and `run-<id>-evidence.zip.sha256`, with the same file permissions as trajectories (QUAL-010), and lives as long as the run's context bundle.
10. In demo mode every finished run has an evidence bundle built from the fakes and the FakeExecutor's canned results, so the download and the check work without customer systems (QUAL-003).
11. When a run has no evidence bundle, the "Evidence" section says why instead of the hash and the button: "Written when the run ends." while it runs; "This run ended before evidence bundles existed." for a run that ended before this requirement was implemented; and the refusal of AC4 ("Not stored: …", in Problem Red) when the secret leak check refused it.
12. The review board (REQ-026) names, in the pull request's line under its title, the run that opened it and each review fix run that pushed to it ("evidence: run 7 `0a1b2c3d4e5f`", "fix run 9 `…`"): the first 12 characters of the run's evidence SHA-256 in mono, linking to that run's "Evidence" section (`/implementation/<id>#evidence`). A run without a bundle is not named there. The review board does not run the check of AC7.
13. The "Evidence" section is never wider than its panel: at 1366 × 900 the page does not scroll sideways; the hash and long file names wrap (as REQ-009 AC3). A Playwright test in `ui/e2e/` covers the section in demo mode: the hash, the download, "Intact" and a run without a bundle.

### Business rules

- The evidence bundle is a copy for people; the factory never reads it to make a decision, and no executor ever receives it (QUAL-001, REQ-011 AC2).
- Text from tickets, the agent's run report, change notes and the trajectory is untrusted (QUAL-004); the bundle keeps it as written and labels it so in `manifest.json`.
- A run that is started again (`run.again`) is a new run with its own evidence bundle; the old one is kept.

### Out of scope

- Signing the bundle with a key (only a SHA-256 for now, ADR-gs3c).
- Review findings and the decisions people make on the review board after the run (REQ-007, REQ-026, REQ-nj7d): they are in the audit log, not in the run's bundle (ADR-gs3c). A review fix run has its own bundle.
- A hash chain over the audit log.
- Starting an executor on a replayed bundle (REQ-011 out of scope).
- Evidence bundles for refinements, triage or retrospective runs that change no code (REQ-028, REQ-029), until the code-changing runs have them.
- Exporting the evidence of many runs at once.
- Showing the evidence bundle on the Needs-you overview (REQ-016) or the metrics page (REQ-035); only a failed check of AC7 might later become a Needs-you item.
- Browsing the bundle's files inside the UI; the run page already shows the patch, report, tests and trajectory.

### Open questions

- Resolved (REQ-h8t7, ADR-v68r): evidence bundles are kept for `Factory:Retention:Days` after the run ended, for ever by default, and go together with the run's context bundle and trajectory; the run and the recorded SHA-256 stay.
- Should a signature be added next to the SHA-256 (ADR-gs3c alternatives)?
