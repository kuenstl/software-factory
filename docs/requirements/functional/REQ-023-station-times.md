## REQ-023: Time per station

- **Status:** Implemented
- **Milestone:** Workshop 2026
- **Rationale:** The complete factory run of the workshop measures the time per station and names the bottleneck (ADR-0023).
- **Gherkin:** `Acceptance/Features/StationTimes.feature`
- **Tests:** `Runs/StationTimesTests`, `Web/WebApiTests` (`/api/stations`); Playwright `ui/e2e/pages.spec.ts` (navigation)
- **Implementation:** `Factory.Core/Runs/StationTimes.cs`, `Factory.Web/Hosting/RunQueries.cs`, `Factory.Web/Api/RunEndpoints.cs`, `ui/src/routes/metrics/*`, `ui/src/routes/stations/+page.ts` (redirect)

### User story

As a team, I want to see how long tickets wait and work at each station of the factory, so that we know which station to improve next.

### Acceptance criteria

1. Each finished run planned from an approved refinement is split into stations: Refinement (chat start to approval), Planning (approval to the run being planned), Implementation (planned to started, then the executor's duration), Verification (the rest of the run: guard, verification, publishing) and Review (run finished to the AI review, when there is one).
2. Every station shows waiting and working apart; their sum is the station's lead time.
3. The section "Station times" of the Metrics page (`/metrics#stations`, REQ-035) lists each station's number of runs and median wait, work and lead time, and each run's lead time per station and in total.
4. The station with the longest median lead time is marked as the bottleneck.
5. The times come from timestamps the factory already stores; negative spans (clock skew, an executor reporting more than the run took) count as zero.
6. Without finished runs the section says there is nothing to measure yet.
7. The station times are available as JSON at `GET /api/stations` (REQ-019) with durations already formatted, and the UI shows them on the Metrics page (REQ-020); `/stations` redirects to `/metrics#stations`.

### Out of scope

- New measurements or timers.
- The time a person takes on the review board (no timestamp is recorded for a decision).

### Open questions

- Should the review station end when a person decides on the last finding? That needs a decision timestamp on review findings.
