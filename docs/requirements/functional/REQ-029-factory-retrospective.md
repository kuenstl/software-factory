## REQ-029: Factory retrospective

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** The factory's configuration improves when someone looks at how its runs went. A report-only run can do the first reading; a person decides what changes in `factory/` (ADR-0031).
- **Gherkin:** `Acceptance/Features/FactoryRetrospective.feature`
- **Tests:** `Runs/RunHistoryTests`, `Configuration/PromptTemplateTests` (`runHistory`)
- **Implementation:** `Factory.Core/Runs/RunHistory.cs`, `Factory.Core/Configuration/PromptTemplate.cs`, `Factory.Web/Hosting/NightRunner.cs` (`RunHistoryAsync`), `factory/prompts/factory-retrospective/`, `Factory.Executors/Fake/Reports/ACME-108.md`

### User story

As a team, I want the factory to read its own recent runs and propose changes to its prompts, skills and run types, so that we improve the factory from evidence instead of guesses.

### Acceptance criteria

1. `factory/run-types.yaml` has a `factory-retrospective` run type at autonomy `report` with a prompt `prompts/factory-retrospective/v1.md`; it may only read.
2. The placeholder `{{runHistory}}` holds the factory's last finished runs (at most 30, newest first, without runs of the retrospective's own run type), one line per run: id, ticket, run type, prompt version, status, failure category, hidden scenario score, guard findings and open questions. It is delimited as untrusted data (QUAL-004), and a line break inside a finding cannot start a new line. The orchestrator reads the run history only for templates that use the placeholder.
3. The prompt asks for one proposal per bullet under `## Open questions`, in the form `factory/<path>: <what to change> (because <runs>)`; the metrics page lists them as findings (REQ-025 AC4).
4. A retrospective changes no file, `factory/` included (it is a protected path), and writes nothing to Jira or Bitbucket.
5. It starts with the "Run retrospective" button on the metrics page (REQ-003 AC10). The demo Jira has the standing ticket ACME-108 for it; the FakeExecutor answers it with a canned run report of two proposals.

### Out of scope

- Applying a proposal: a person edits `factory/`, and the commit is recorded with the next run (REQ-010 AC2).
- Reading trajectories or review decisions.

### Open questions

- None.
