## REQ-034: Implementation plan and plan review

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** A plan error costs minutes to fix. The same error in code costs hours. Station 2 turns an approved spec into a checked plan of small tasks before an agent writes code.
- **Gherkin:** `Acceptance/Features/ImplementationPlan.feature`, `Acceptance/Features/DemoNight.feature`, `Acceptance/Features/RunStart.feature`
- **Tests:** `Planning/PlanReviewTests`, `Planning/DemoPlanningAgentTests`, `Planning/CopilotPlanningAgentTests`, `Web/PlanningServiceTests`, `Web/PlanApiTests`, `Domain/AttentionTests`; Playwright `ui/e2e/demo-day.spec.ts`
- **Implementation:** `Factory.Core/Domain/ImplementationPlan.cs`, `Factory.Core/Planning/*`, `Factory.Executors/Fake/DemoPlanningAgent.cs`, `Factory.Executors/Copilot/CopilotPlanningAgent.cs`, `Factory.Web/Hosting/PlanningService.cs`, `Factory.Web/Api/PlanEndpoints.cs`, `factory/planning/*`, `ui/src/routes/plan/*`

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
5. A draft plan can be edited: its tasks (added, changed, removed) and the four texts. The page shows each task as text: title, size, risk, check, only the rules it covers, and its files as a list. Edit opens one task, or the four texts, as a form; an approved plan is text only. Approval is refused, naming the checks that fail, until all five are met; then a person approves it.
6. "Split" asks the agent (`factory/planning/split.md`) to split one task into smaller tasks that keep its rules and check. The demo agent splits a task into one task per file. The Split button shows only on a task of size `L`, the size that fails check 3.
7. Open questions lead back to refinement: the plan page links to the ticket's refinement, and a plan with open questions cannot be approved.
8. "Write plan again" replaces a draft with a new research and plan. An approved plan is not changed again. A plan belongs to one approved refinement; after the ticket is refined again, it needs a new plan.
9. An approved plan is the context bundle's `plan.md` for its runs (REQ-011): the tasks in order, each with its files, rules, check, size and risk, then risk, rollback and out of scope. The bundle's `impact-files.txt` holds the files of the plan's tasks, each once, in the order the tasks name them.
10. Writing, editing, splitting, choosing the run type and approving a plan are recorded in the audit log.
11. A plan carries the run type its approval starts (REQ-003 AC1, ADR-0051). Writing a plan picks it from the ticket's Jira issue type (REQ-010 AC10). The plan page shows it in words (its description and the issue type it came from); while the plan is a draft a person can change it to another run type that is not at autonomy `report`. The approve button says "Approve and start". After approval the page shows the state of the plan's latest run.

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
