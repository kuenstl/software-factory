## REQ-016: "Needs you" overview

- **Status:** Implemented
- **Milestone:** UI refresh (between 3 and 4)
- **Rationale:** People open the factory to find what waits for a human. The overview leads with that instead of a ticket table (structure chosen by the product owner on 2026-11-20).
- **Gherkin:** `Acceptance/Features/NeedsYou.feature`, `Acceptance/Features/HealthAndSettings.feature` (Renew token)
- **Tests:** `Domain/AttentionTests`, `Web/DemoModeTests`
- **Implementation:** `Factory.Core/Domain/Attention.cs`, `Factory.Web/Api/OverviewEndpoints.cs`, `ui/src/routes/+page.svelte`, `ui/src/routes/+layout.svelte`

### User story

As a developer, I want the overview to list what needs me, grouped by the four stages, so that I can clear it without searching every page.

### Acceptance criteria

1. The overview lists one item per thing that waits for a person, each with its stage, its subject (ticket, run or pull request) and the action that clears it.
2. Items come from these rules, and only these:
   - a ticket without a refinement → stage I, "Refine";
   - a refinement in state Drafted → stage I, "Approve spec";
   - an approved refinement without a plan → stage II, "Write plan" (REQ-034);
   - a plan in state Drafted → stage II, "Review plan";
   - an approved plan whose ticket has no run → stage II, "Start a run";
   - a run that ended Failed or Rejected, or whose result is Blocked → stage III, "Read the report" (the Implementation page, REQ-006, is stage III's page);
   - a pull request with open review findings → stage IV, "Decide on N findings" (one item per pull request);
   - an invalid factory configuration → "Fix factory/" with the number of problems, listed first;
   - a token that expires within 14 days or has expired → "Renew token" with the system and the date (REQ-008 AC2), after the configuration.
3. Items are ordered: configuration first, then tokens (soonest first), then by stage I to IV, then by ticket key or run id.
4. The navigation shows the number of items per stage next to the stage.
5. With no item, the overview says that nothing needs you and still lists the tickets.
6. Every ticket stays listed on the overview with its key, summary, Jira status and refinement state (REQ-001 AC2).

### Business rules

- Stages: I Refine, II Plan, III Implementation, IV Review; the numbering follows the order of the factory's workflow. Stage III is named after the station it covers, the unattended runs; its page lists the latest runs (REQ-006).
- State is never shown by colour alone: every marker carries a text label.

### Out of scope

- Budget warnings (milestone 6) join the inbox when that feature exists.
- Assigning items to people; there are no roles.

### Open questions

- None.
