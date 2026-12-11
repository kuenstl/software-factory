## REQ-028: Triage runs

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** Tickets reach refinement in every state of completeness. A report-only run can read a ticket and the code before a person spends time on it (ADR-0031).
- **Gherkin:** `Acceptance/Features/Triage.feature`, `Acceptance/Features/RunStart.feature` (one button)
- **Tests:** `Executors/FakeExecutorTests` (report per run type, no patch without `write`), `Configuration/PromptTemplateTests` (`runTypes`), `Acceptance/Features/FactoryConfiguration.feature` (the triage prompt lists the run types)
- **Implementation:** `factory/prompts/triage/`, `Factory.Executors/Fake/FakeExecutor.cs` (`LoadReport`), `Factory.Executors/Fake/Reports/ACME-103.triage.md`, `Factory.Core/Bundles/BundleBuilder.cs` (`runTypes`)

### User story

As a team, I want the factory to triage new tickets at night, so that in the morning we know which ones are bugs, which run type fits each and what we must ask the reporter before refining.

### Acceptance criteria

1. `factory/run-types.yaml` has a `triage` run type at autonomy `report` (REQ-024) with a prompt `prompts/triage/v1.md`; it may read and run the build and tests, but not write.
2. The prompt asks for the kind of work (`bug`, `feature`, `refactoring`, `chore`), for a bug whether steps, expected and actual behaviour are in the ticket and where the cause may be, the run type that fits out of the configured ones, which the placeholder `{{runTypes}}` lists (or "a person"), and the files to start with; one finding per bullet under `## Open questions`, starting with `kind: …` and `run type: …`, then one question to the reporter per missing piece of information.
3. A triage can be started for any synced ticket without a refinement (REQ-024 AC4), with the "Triage" button on the ticket's refinement page (REQ-003 AC10); the metrics page lists its open questions as findings (REQ-025 AC4).
4. A triage changes no file and writes nothing to Jira or Bitbucket (REQ-024 AC2).
5. In demo mode the FakeExecutor answers a triage of ACME-103 with a canned run report (`Fake/Reports/ACME-103.triage.md`): kind feature, run type implement-ticket and four questions to the reporter. A canned report named `<key>.<run type>.md` wins over `<key>.md`. A run type that denies `write` never gets a canned patch: a triage of a ticket with a canned fix (ACME-101) ends `Blocked` with an open question instead of being rejected by the patch guard.

### Out of scope

- Writing the triage into Jira or changing the ticket's type or labels: a person does that.
- Planning a triage automatically for every new ticket.

### Open questions

- Should the metrics page group findings by run type once a night holds both scans and triages?
