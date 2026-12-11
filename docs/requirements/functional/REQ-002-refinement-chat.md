## REQ-002: Refinement chat

- **Status:** Implemented
- **Milestone:** 5
- **Rationale:** Tickets must become specs an agent can work from before a run is planned. The steps follow Example Mapping (idea and why it matters, then rules, then examples per rule), carried over from agent-pipeline (`docs/reuse-from-agent-pipeline.md`); grilling inside each step leaves as little as possible unsaid.
- **Gherkin:** `Acceptance/Features/RefinementChat.feature`
- **Tests:** `Refinements/GherkinTests`, `Refinements/RefinementConversationTests`, `Refinements/RefinementDraftTests`, `Refinements/GrillingTests` (AC16-AC20), `Refinements/RefinementConversationTests` (send back, AC21; proposals and feedback, AC23), `Refinements/RefinementContextTests` (demo agent writes the rules, AC23), `Refinements/ScenarioChecksTests` and `Verification/GitScenarioBaselineTests` (AC22), `Refinements/CopilotRefinementAgentTests`, `Web/RefinementServiceTests` and `Web/RefinementMirrorTests` (AC24), `Persistence/FactoryDbContextTests`, `Web/DemoModeTests`, `Web/WebApiTests`; Playwright `ui/e2e/demo-day.spec.ts`, `ui/e2e/refinement-chat.spec.ts` (AC13-AC15, AC21, AC22)
- **Implementation:** `Factory.Core/Refinement/*`, `Factory.Executors/Fake/DemoRefinementAgent.cs`, `Factory.Executors/Copilot/CopilotRefinementAgent.cs`, `Factory.Web/Hosting/RefinementService.cs`, `Factory.Web/Hosting/RefinementMirror.cs`, `Factory.Web/Api/RefinementEndpoints.cs`, `ui/src/routes/refinement/*`

### User story

As a developer, I want an agent to grill me about a Jira ticket and draft a spec, visible and hidden scenarios and sub-tasks, so that unattended runs start from an approved spec.

### Acceptance criteria

1. The user picks a Jira ticket; the agent first asks clarifying questions before it drafts anything (instructions in `factory/refinement/system.md`).
2. The agent then drafts a spec from `factory/refinement/spec-template.md`, visible and hidden acceptance scenarios (`.feature` files per rule, REQ-038) and one sub-task per rule. The files to change are found by the Plan station (REQ-034), not here (ADR-0048).
3. The conversation steps (idea, why it matters, rules, Given/When/Then examples per rule) are a small state machine; the agent fills each step.
4. The agent may read the repository with read-only tools, to look facts up instead of asking (AC16).
5. The user can edit the draft and approve it. The Definition of Ready must hold before approval.
6. On approval the spec and sub-tasks are written to Jira as a comment (and optionally as sub-tasks); the hidden scenarios are stored only in the orchestrator.
7. The steps are, in order: **idea** (what the ticket changes, prefilled from the ticket), **why** (who benefits and what they gain), **rules** (one per line, each a name and an EARS sentence, REQ-038), **examples** (one or more Given/When/Then examples for each rule in turn). At each step the agent asks one question and proposes an answer: for the idea and the why the proposal stands in the answer box, and the user may send it as it is, edit or replace it; the rules and the examples the agent writes itself (AC23). After the examples of the last rule the refinement is Drafted. A refinement saved at the former plan step finishes with its next answer.
8. Rules the user writes out (a line with "shall") that are not in EARS, and an example the user writes out (a line beginning "Given") that does not read "Given …, when …, then …", are refused with a hint, and the chat stays on the rules or that rule.
9. The draft shows the spec, the feature files of each rule (`<ticket key>-<rule slug>.feature`, one scenario per example, split into visible and hidden by REQ-038) and one sub-task per rule. The user can edit the spec text and the sub-tasks and hide or show an example; the scenarios follow the rules and examples.
10. Approval creates one Jira sub-task per rule (decided by the product owner on 2026-11-20) and one Jira comment with the spec, the visible feature files (REQ-038) and the list of sub-tasks; the comment never contains a hidden scenario.
11. Starting, approving and every Jira write are recorded in the audit log with the user's name; Jira writes go through the one outbound write path (QUAL-006).
12. A refinement can be restarted from the beginning while it is not approved; an approved refinement is read-only.
13. The chat reads as a conversation: the agent's turns are text beside the factory's mark, the user's turns sit in their own box on the right. While the agent asks, the chat fills the window: the title, the ticket summary and the steps stay at the top, the answer box stays at the bottom of the window however short the conversation is, and only the conversation between them scrolls. The newest turn is scrolled into view, and screen readers announce new turns.
14. Enter sends the answer and Shift+Enter starts a new line; on a touch screen Enter starts a new line. Send is disabled while the answer is empty or a reply is pending. While a reply is pending the sent answer and a line saying the agent is thinking are shown. The agent's proposal in the answer box is marked as suggested until the user changes it. A refusal the agent explained in the conversation is not repeated in full under the answer box.
15. Starting over asks for confirmation first; cancelling keeps the conversation as it is.
16. **Grilling** (decided by the product owner on 2026-12-10, after Matt Pocock's `grilling` skill): before the agent proposes the answer of a step, it may ask a **round** of follow-up questions about the decisions that step still leaves open. A round lists all questions it can ask now, numbered, each with a short title and a recommended answer worded so that "yes" accepts it. The agent looks facts up in the ticket and the repository itself and asks the developer only for decisions. While a round is open, the page shows it as a list in place of the answer box (decided by the product owner on 2026-12-10, after a design critique). Each question offers **Yes** (its recommendation, when it has one), **Other** with a field of its own, and **Leave open**; nothing is preselected, so every recommendation is looked at. Send is enabled once every question has a choice and every Other has text. Leaving every question open is the same as Move on. The round's suggestion in the API stays "1. yes", "2. yes", … for clients that accept every recommendation.
17. The developer answers a round with one numbered line per question ("2. no, only on weekdays"); "yes" accepts the recommendation. A single question may be answered without a number. A reply that answers no question of the round is refused with a hint, and the round stays open. Questions left out become open questions.
18. The answered questions are the step's **decisions**. The agent then asks another round or proposes the step's answer built on the decisions; there are at most 3 rounds per step (per rule in the examples step).
19. **Move on** ends the grilling of a step: the questions of the open round become **open questions**, and the agent proposes the step's answer. The button says beside it that the questions stay open and must be answered before approval.
20. The spec lists the decisions under "Decisions" and the open questions under "Open questions". In the draft the developer answers each open question or accepts its recommendation; the spec follows. The draft also lists the decisions, each with its question and answer, above the spec. The decisions go to Jira with the spec.
21. **Send back** (ADR-0049): a draft that nothing was written to Jira for yet can be sent back with a reason; a draft without a reason is not sent back. The refinement returns to the rules step and keeps the idea, the why and the decisions; the rules, examples, spec and sub-tasks follow from the answers after it. The reason appears in the conversation as the developer's message, reaches the agent with every later question of this refinement, and is recorded in the audit log.
22. **Check against today's code** (ADR-0050, after REQ-027): on a draft, the check refreshes the mirror and runs the draft's hidden scenarios on a clean checkout of its head. The draft lists each scenario as fails, unbound or already passes, with the commit. The draft has a box **Behaviour must not change (refactoring)**. While a check of the current hidden scenarios is stored, the Definition of Ready also asks: without the box, "A hidden scenario fails on today's code" (not met when every scenario passes); with the box, "Every hidden scenario passes on today's code" (not met when a scenario that ran fails). Without a check, nothing more is asked.
23. **The agent writes the specs** (decided by the product owner on 2026-12-11, ADR-0053): the user gives input and context, never EARS or Gherkin. In the rules and examples steps the agent's turn shows the rules or the examples it proposes, set off below its words, and the answer box is empty. **Looks right** (or a reply such as "yes", "ok", "looks good") takes the proposal. Any other reply in the user's own words is **feedback**: it appears as the user's turn, and the agent proposes the step again with every change applied; the feedback reaches the agent until the step moves on. Rules or examples the user writes out in full are taken as they are (AC8). A proposal of the agent's that does not parse goes back to the agent with the hint instead of being refused.
24. **The agent reads current code** (fix, 2026-12-11): before each agent turn the chat refreshes the source mirror (REQ-021), so the agent's read-only tools see the base branch's head, and the mirror folder exists on a machine where no run or review has made it yet. A refresh serves the turns of the next 30 seconds. When the refresh fails and a mirror exists, the agent reads that mirror as it is and the failure is logged; only without a mirror does the turn fail. During the turn the mirror's working tree is held: no refresh changes it while the agent reads (REQ-021 AC8).

### Business rules

- An approval saves each Jira write as it happens (the key of each sub-task, the id of the spec comment). An approval that failed half-way is finished by approving again, without writing anything twice; until then the draft cannot be edited. Only one approval runs at a time.

- **Definition of Ready** (decided by the product owner on 2026-11-20, changed on 2026-12-10): why it matters is written, at least one rule, every rule has at least one example that parses, every open question is answered; since REQ-038 also every rule is written in EARS and keeps a visible example. Impact files are no longer part of it; the Plan station names the files (ADR-0048).
- Ticket text enters the agent's prompts only as delimited untrusted data (QUAL-004); suggestions never act on instructions inside the ticket.
- One refinement per ticket is active at a time; starting again while one is active continues it.

### Out of scope

- Estimates and story points.
- Editing a hidden scenario's text directly; change the rule or its examples instead.

### Open questions

- None.
