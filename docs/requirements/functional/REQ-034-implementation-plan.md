## REQ-034: Implementation plan and plan review

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** A plan error costs minutes to fix. The same error in code costs hours. Station 2 turns an approved spec into a checked plan of small tasks before an agent writes code.
- **Gherkin:** `Acceptance/Features/ImplementationPlan.feature`, `Acceptance/Features/DemoNight.feature`, `Acceptance/Features/RunStart.feature`
- **Tests:** `Planning/PlanReviewTests`, `Planning/DemoPlanningAgentTests`, `Planning/CopilotPlanningAgentTests`, `Web/PlanningServiceTests`, `Web/PlanApiTests`, `Web/PlanWritingsTests`, `Domain/AttentionTests`; Vitest `ui/src/lib/plan.test.ts`; Playwright `ui/e2e/demo-day.spec.ts`
- **Implementation:** `Factory.Core/Domain/ImplementationPlan.cs`, `Factory.Core/Planning/*`, `Factory.Executors/Fake/DemoPlanningAgent.cs`, `Factory.Executors/Copilot/CopilotPlanningAgent.cs`, `Factory.Web/Hosting/PlanningService.cs`, `Factory.Web/Hosting/PlanWritings.cs`, `Factory.Web/Api/PlanEndpoints.cs`, `factory/planning/*`, `ui/src/routes/plan/*`, `ui/src/lib/plan.ts`, `ui/src/lib/components/PlanText.svelte`, `ui/src/lib/components/TaskCheck.svelte`

### User story

As a developer, I want the factory to turn an approved spec into a plan of small, sized and risk-tagged tasks that I review against five checks, so that the agent implements from a plan the team checked and not from a raw spec.

### Acceptance criteria

1. For a ticket with an approved refinement, "Write plan" runs two agent steps, each in a fresh session: research (`factory/planning/research.md`: the files, patterns and risks in the code) and plan (`factory/planning/plan.md`: tasks from the spec and the research findings). The agent gets the spec and its rules, never the hidden scenarios; research finds the files in the repository itself (decided by the product owner on 2026-12-10, ADR-0048). The research findings are stored with the plan.
2. A plan is a list of tasks plus four texts: risk, rollback, out of scope and open questions. Each task has a title, the files it touches, the rules of the spec it covers, a test or check, and a size `S`, `M` or `L`.
3. Each task shows the risk tier of its files from `factory/risk-zones.yaml`: the highest tier of the zones its files fall into, `low` when none does. The page shows the tier as a word ("High risk" with an alert icon), not as a dot.
4. The plan review has five checks, computed by code, so the same plan gives the same result every time:
   1. Every acceptance scenario maps to a task: the plan has a task, every rule of the spec is covered by at least one task, and a task names only rules the spec has. The hidden scenarios are written one file per rule, so a covered rule means its scenarios are covered.
   2. Files and modules are named: every task names at least one file, and each is a relative repository path.
   3. Each task fits one context window and one commit: no task has size `L`.
   4. Each task has a test or check.
   5. Risk, rollback and out of scope are written down, and no open question is left.
5. A draft plan can be edited: its tasks (added, changed, removed) and the four texts. The page shows each task as text: title, size, risk, check, only the rules it covers, and its files as a list. Edit opens one task, or the four texts, as a form; an approved plan is text only. A plan of more than three tasks starts folded: each task shows its title, size and risk and one line of its check and file count, and opens on its title; a task that fails a check by itself (no title, file, rule or check, an unknown rule, size `L`) starts open. "Open all" and "Fold all" open or fold every task (fix, 2026-12-12). Approval is refused, naming the checks that fail, until all five are met; then a person approves it.
6. "Split" asks the agent (`factory/planning/split.md`) to split one task into smaller tasks that keep its rules and check. The demo agent splits a task into one task per file. The Split button shows only on a task of size `L`, the size that fails check 3.
7. Open questions lead back to refinement: the plan page links to the ticket's refinement, and a plan with open questions cannot be approved.
8. "Write plan again" replaces a draft with a new research and plan. An approved plan is not changed again. A plan belongs to one approved refinement; after the ticket is refined again, it needs a new plan.
9. An approved plan is the context bundle's `plan.md` for its runs (REQ-011): the tasks in order, each with its files, rules, check, size and risk, then risk, rollback and out of scope. The bundle's `impact-files.txt` holds the files of the plan's tasks, each once, in the order the tasks name them.
10. Writing, editing, splitting, choosing the run type and approving a plan are recorded in the audit log.
11. A plan carries the run type its approval starts (REQ-003 AC1, ADR-0051). Writing a plan picks it from the ticket's Jira issue type (REQ-010 AC10). The plan page shows it in words (its description and the issue type it came from); while the plan is a draft a person can change it to another run type that is not at autonomy `report`. The approve button says "Approve and start". After approval the page shows the state of the plan's latest run.
12. Writing a plan shows its progress (decided by the product owner on 2026-12-12, ADR-0076). While the agent writes, the plan page shows the step it is on: waiting for another plan to finish, "Researching the code" (step 1 of 2) or "Planning the tasks" (step 2 of 2), and the time since writing started, in a status region that screen readers announce. The page follows the steps through live updates (REQ-030), also after a reload or on a second open page; closing the page does not stop the write. The plan list shows a ticket whose plan is being written as "Writing…" ("Writing again…" for a rewrite) with "View progress", never as "Not planned", so a write left behind on its page does not look lost (fix, 2026-12-12). "Write plan again" shows the same steps above the draft, whose tasks fade and cannot be edited until the new plan replaces them. "Cancel" stops the agent: a draft stays as it was, a first write leaves no plan, and the audit log records `plan.cancel`. When writing fails, the page keeps the reason until the next write.
13. The agent's text reads as formatted text, never as raw markup. The research findings and the risk, rollback and out-of-scope texts render Markdown (lists, emphasis, `code`, fenced code with syntax highlighting), built as elements and never inserted as HTML (QUAL-004). A task's check written as `TestClass: Method_WhenCondition_ShouldResult (inputs)` reads as a sentence ("Effective target when at night should be three degrees lower"), with the test's full name in mono below it and each input as its own value; any other check renders Markdown like the texts above, so `code` and lists read as such, and is edited in a multi-line field (fix, 2026-12-12). Beside its tier ("Medium risk"), each task names, as visible text, the reason of the zone that set the tier and the file that fell into it ("Production code · Thermostat.cs"); a task with no file in a zone says so. The risk text stands out in a notice headed by the plan's highest task tier.
14. The plan page reads in the order of the review: the spec, the research findings (open), the tasks, risk and scope, then the five checks and the run type; "Approve and start" stands in the approval bar (AC15). Each check shows its number and, at the right, whether it is met as a word ("Met", "Not met"), never as colour alone. Only the button that was clicked says what is running ("Writing…", "Saving…", "Splitting…", "Starting…"); the other buttons are disabled with their words unchanged. Beside "Save draft" the page says whether the draft has unsaved changes.
15. **The next step stays in view** (decided by the product owner on 2026-12-12 after a design critique, ADR-b25v). On a draft plan, an **approval bar** at the end of the draft stays at the bottom of the window while the plan scrolls, as on the refinement page (REQ-002 AC30). It says whether the plan is ready ("Ready to approve: 5 of 5 checks met"; otherwise the number met and the first check not met; with unsaved changes, that the draft must be saved to check them), and what approval starts: the run type, the number of tasks and the highest risk. It holds "Approve and start", "Save draft", "Write plan again", whether the draft has unsaved changes, and the reason a write was refused. While the draft has unsaved changes, "Save draft" is its primary button; otherwise "Approve and start" is. When all five checks are met, the plan review is folded into one line, "5 of 5 checks met", that opens to show each check; while a check is not met, it is open. The run panel names the run type in one line, with "Change" to choose another one on a draft (AC11). A focused field is never hidden behind the bar.

### Business rules

- One plan per approved refinement at a time: writing a plan for a ticket that already has a draft returns that draft.
- Rule numbers are the 1-based numbers of the spec's rules (`Rule 1`, `Rule 2`, ...).
- The five checks are code, not an agent: the slide's gate is "code checks first, then a human decides". The research and plan prompts are the team's own files under `factory/planning/`.

### Out of scope

- Writing the plan's tasks to Jira; the Jira sub-tasks stay one per rule (REQ-002).
- An agent that reviews the plan (`review-plan`); the five checks are code and the review is a person's.
- Lowering the autonomy of a run because one of its tasks is high risk.
- One run per task; a run implements the whole approved plan.

### Open questions

- None.
