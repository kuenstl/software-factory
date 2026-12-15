## REQ-035: Metrics

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** The workshop's control room measures the factory with delivery metrics: stability and throughput together, every speed number with a quality partner, and numbers for the team, never to rate a person (ADR-0043). The page replaces the per-night morning report as the place to learn from the runs.
- **Gherkin:** `Acceptance/Features/Metrics.feature`
- **Tests:** `Runs/FactoryMetricsTests`, `Runs/RunListTests` (diff size), `Web/WebApiNightTests` (metrics), `Web/WebApiTests` (`/api/metrics`); Vitest `ui/src/lib/format.test.ts` (`ratio`); Playwright `ui/e2e/demo-day.spec.ts` (Metrics), `ui/e2e/pages.spec.ts` (navigation)
- **Implementation:** `Factory.Core/Runs/FactoryMetrics.cs`, `Factory.Core/Runs/RunList.cs` (`ChangedLines`), `Factory.Core/Runs/StationTimes.cs`, `Factory.Web/Hosting/RunQueries.cs`, `Factory.Web/Api/RunEndpoints.cs`, `Factory.Web/Api/ApiContracts.cs` (`MetricsDto`), `ui/src/routes/metrics/*`

### User story

As a team, I want one page with the factory's lead time, autonomy, cost and gate results, each paired with a quality number, and with what the runs suggest we change, so that we improve the factory from evidence and do not chase a single number.

### Acceptance criteria

1. The page "Metrics" (`/metrics`) is in the navigation's "Factory" group. Its numbers cover every run the factory has stored; they are team numbers and name no person.
2. **Lead time** shows the median lead time of finished runs from the start of their refinement to their AI review (the flows of REQ-023), the flow efficiency (work time ÷ lead time over those flows), the median review time (the Review station: run finished to AI review) and, as its quality partner, the rework rate. Below it, the section **Station times** breaks the lead time down per station and per run (REQ-023).
3. **Autonomy and quality** shows the share of ended runs that finished without help (succeeded), and as its quality partners the hidden scenarios passed over all scored runs, the runs the patch guard rejected and the number of runs per cause category (REQ-006 business rules).
4. **Cost** shows the tokens of all ended runs, the median tokens per run, the tokens per pull request (all tokens ÷ runs that opened one) and, as its quality partner, the runs that went over budget. Cost is in tokens; the factory stores no prices.
5. **Gates and noise** shows the pass rate of each gate: the patch guard, the tests, the hidden scenarios and the AI review; and the noise rate of the AI review.
6. **Improve the factory** shows the A/B comparisons (runs of one experiment group side by side with status, scenario score, tokens and diff size (the lines the patch adds and removes), and the better one named once every run of the group has ended: higher scenario score, then fewer tokens; until then the comparison names no better run and says how many runs it waits for), the findings of report-level runs (REQ-025 AC4), and the open questions of the other runs as suggested improvements, each with its ticket and the file to improve. All three are newest first.
7. A rate shows its count and its base ("4 of 5"), and a rate without a base shows "–" and never 0 %.
8. Without ended runs the page says there is nothing to measure yet and links to the run planner.
9. The metrics are available as JSON at `GET /api/metrics` (REQ-019) with durations already formatted, and the UI has the page at `/metrics` (REQ-020).

10. **Posted comments acted on.** Gates and noise also shows, as the noise after posting, how many of the AI review's posted findings were acted on: a review fix took them or a later review found their lines changed (REQ-007 AC15, ADR-h9xg). The rest count as ignored so far.

### Business rules

- Ended run: Succeeded, Failed, Rejected or Cancelled. Planned and running runs are not counted.
- Rework rate: tickets with more than one ended implementing run, counting the runs of one experiment group as one, ÷ tickets with an ended implementing run. Implementing runs are those not of a report-level run type (REQ-024).
- Patch guard gate: checked are runs that succeeded, were rejected, or failed after the executor succeeded; passed are those not rejected. Tests gate: verified runs; passed are those without a failed test. Hidden scenarios gate: runs with scenarios; passed are those that passed all. AI review gate: reviewed pull requests; passed are those without a finding of severity major or critical that was not dismissed.
- Noise rate: dismissed findings ÷ decided findings (accepted, posted or dismissed). Open findings are not decided.
- Posted comments acted on: posted findings acted on ÷ posted findings. A posted finding is acted on when a later review marked it so, or a review fix run that took it succeeded.
- Suggested file: a question naming a file, build, test or command → AGENTS.md or a skill; a question about expected behaviour (should, expected, which, when) → the spec; otherwise the prompt.

### Out of scope

- Deployment frequency, change failure rate, time to restore and escaped bugs: the factory does not see deployments or production.
- Trends over time and targets; the team reads the numbers in its retrospective.
- Money: a price per token differs per model and contract.

### Open questions

- Should the numbers cover a window, such as the last 30 days, once a team has months of runs?
