## REQ-016: "Needs you" overview

- **Status:** Implemented
- **Milestone:** UI refresh (between 3 and 4)
- **Rationale:** People open the factory to find what waits for a human. The overview leads with that instead of a ticket table (structure chosen by the product owner on 2026-11-20).
- **Gherkin:** `Acceptance/Features/NeedsYou.feature`, `Acceptance/Features/HealthAndSettings.feature` (Renew token)
- **Tests:** `Domain/AttentionTests`, `Web/DemoModeTests`, `ui/src/lib/inbox.test.ts`
- **Implementation:** `Factory.Core/Domain/Attention.cs`, `Factory.Web/Api/OverviewEndpoints.cs`, `Factory.Web/Api/RunEndpoints.cs` (mark as read), `ui/src/lib/inbox.ts`, `ui/src/routes/+page.svelte`, `ui/src/routes/+layout.svelte`, `ui/src/routes/implementation/[id]/+page.svelte`

### User story

As a developer, I want the overview to list what needs me, grouped by the four stages, so that I can clear it without searching every page.

### Acceptance criteria

1. The overview lists one item per thing that waits for a person, each with its stage, its subject (ticket, run or pull request) and the action that clears it.
2. Items come from these rules, and only these:
   - exactly one ticket without a refinement → stage I, "Refine"; two or more → one item for all of them, stage I, "Choose one" on the Refine page, its subject the number of tickets, its detail the first three keys and how many more, and its ticket the first of them (the getting-started page links it, REQ-036 AC3) (the backlog is not a decision; added 2026-12-13 after a day of use filled the inbox);
   - a refinement in state Drafted → stage I, "Approve spec";
   - an approved refinement without a plan → stage II, "Write plan" (REQ-034);
   - a plan in state Drafted → stage II, "Review plan";
   - an approved plan whose ticket has no run → stage II, "Start a run";
   - a run that ended Failed, Rejected or Cancelled, or whose result is Blocked, as long as AC7 keeps it → stage III, "Read the report" on the run's own page (REQ-006 AC9); its subject is the ticket key and its detail says how the run ended, e.g. "Run 7 failed";
   - a pull request with open review findings → stage IV, "Decide on N findings" (one item per pull request);
   - an invalid factory configuration → "Fix factory/" with the number of problems, listed first;
   - a token that expires within 14 days or has expired → "Renew token" with the system and the date (REQ-008 AC2), after the configuration;
   - a run type that keeps running out of budget (AC9) → "Check the budget", after the tokens.
3. Items are ordered: configuration first, then tokens (soonest first), then budget warnings by run type, then by stage I to IV, then by ticket key or run id. In stage I the folded tickets without a refinement come last, after the refinements a person has started.
4. The navigation shows the number of items per stage next to the stage; the folded item of AC2 counts once.
5. With no item, the overview says that nothing needs you and still lists the tickets.
6. Every ticket stays listed on the overview with its key, summary, Jira status and refinement state (REQ-001 AC2).
7. A run's report leaves the overview once it was read: the run's page offers "Mark as read" until someone has used it, which records who read it and when and writes `run.read` to the audit log; and a later run of the same ticket and run type replaces the earlier report, whatever that later run's state.
8. The overview groups the items by stage, configuration and tokens first as "Factory": each group has a header with the stage's chip, name and number of items, and its rows carry no chip of their own. Keys never wrap: the key column is as wide as the longest key (7 to 20 characters), so every detail starts at the same place.
9. A run type of which 3 or more runs ended over budget (tokens, AI credits or tool calls) or timed out within the last 7 days, today included, has one item under "Factory": "Check the budget", its subject the run type, its detail "3 of 5 runs in the last 7 days ended over budget or timed out" (those runs out of all runs of the run type that ended in those days). It opens the Implementation page, where each run says how it stopped (REQ-006 AC3). Each run's own report still waits as AC2 and AC7 say; this item is about the pattern, so marking reports as read does not clear it. It goes when fewer than 3 such runs are left in the 7 days: the team raises the budget in `factory/budgets.yaml` or plans smaller work, and the old runs age out.

### Business rules

- Stages: I Refine, II Plan, III Implementation, IV Review; the numbering follows the order of the factory's workflow. Stage III is named after the station it covers, the unattended runs; its page lists the latest runs (REQ-006).
- State is never shown by colour alone: every marker carries a text label.

### Out of scope

- Dismissing a budget warning by hand, and warnings for the night's run limit: the warning follows the runs of the last 7 days (AC9).
- Assigning items to people; there are no roles.

### Open questions

- None.
