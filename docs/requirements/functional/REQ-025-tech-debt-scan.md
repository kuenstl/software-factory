## REQ-025: Tech-debt scan

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** Scaling out implementation includes a nightly tech-debt scan that feeds the backlog without touching the code (ADR-0023).
- **Gherkin:** `Acceptance/Features/TechDebtScan.feature`
- **Tests:** `Runs/FactoryMetricsTests` (findings), `Executors/FakeExecutorTests` (canned report), `Configuration/FactoryConfigLoaderTests`
- **Implementation:** `factory/run-types.yaml` (`tech-debt-scan`), `factory/prompts/tech-debt-scan/v1.md`, `Factory.Core/Runs/FactoryMetrics.cs` (`Finding`), `Factory.Executors/Fake/FakeExecutor.cs`, `Factory.Executors/Fake/Reports/ACME-106.md`, `Factory.Connectors/Fakes/DemoData.cs` (ACME-106), `Factory.Web/Hosting/RunQueries.cs`, `ui/src/routes/metrics/*`

### User story

As a team, I want the factory to scan our code for tech debt at night and list what it found, so that we can turn the worst findings into tickets.

### Acceptance criteria

1. `factory/run-types.yaml` has a `tech-debt-scan` run type at autonomy `report` (REQ-024) with a prompt `prompts/tech-debt-scan/v1.md`; it may read and run the build and tests, but not write.
2. The prompt says what counts as tech debt and asks for one finding per bullet under `## Open questions`, worst first, each naming a file.
3. A scan can be started for any synced ticket with the "Scan tech debt" button on the metrics page (REQ-003 AC10); the demo Jira has the standing ticket ACME-106 for it.
4. The metrics page (REQ-035 AC6) lists the open questions of succeeded report-level runs as findings, candidates for new tickets, and not as suggested improvements.
5. A scan changes no file and writes nothing to Jira or Bitbucket (REQ-024 AC2).
6. In demo mode the FakeExecutor answers ACME-106 with a canned run report: real findings about the demo repository and no patch.

### Out of scope

- Planning the scan automatically every night: it is planned like any run, or started now.
- Creating Jira tickets from findings.

### Open questions

- Should the scheduler plan standing report-level runs every night on its own?
