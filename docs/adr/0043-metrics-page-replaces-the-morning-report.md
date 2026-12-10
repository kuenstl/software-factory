# ADR-0043: A metrics page and a list of the latest runs replace the morning report

- **Status:** Accepted
- **Date:** 2026-12-10
- **Requirements:** REQ-006, REQ-016, REQ-025, REQ-035
- **Supersedes:** the morning report as the night's one page in [ADR-0013](0013-night-pipeline-in-the-orchestrator.md), and "the morning report lists them" in [ADR-0023](0023-workshop-2026-agenda-additions.md) and [ADR-0031](0031-bug-fixing-triage-model-routing-and-retrospectives.md)

## Context

The morning report showed one night's runs: how each stopped, A/B comparisons,
findings and suggested improvements. Since ADR-0040 runs start now, so a night
is no longer the natural unit to read them by. The workshop's control room
measures the factory with delivery metrics: stability and throughput together,
every speed number with a quality partner, team numbers that never rate a
person, because a number that is rewarded alone gets gamed (Goodhart, Campbell).
The product owner asked to remove the morning report and add a page for metrics.

## Decision

- Stage III (Implementation, REQ-016) is the page `/implementation`: the latest
  50 runs, newest first, with how each stopped and what its checks found
  (REQ-006). It has no night navigation. `GET /api/runs` serves it;
  `GET /api/morning-report` is gone.
- A new page `/metrics` in the navigation's "Factory" group (REQ-035), served by
  `GET /api/metrics` and computed by the pure `FactoryMetrics` in Core over all
  stored runs: lead time, autonomy, cost (in tokens) and gate pass rates, each
  speed number with a quality partner, plus the A/B comparisons, findings of
  report-level runs and suggested improvements that the morning report had.
- The metrics come only from what the factory already stores (runs, results,
  refinements, AI reviews and their findings), like the station times
  (ADR-0023). A rate is a count and its base; without a base it shows "–",
  never 0 %.

## Alternatives

- Keep the morning report and add metrics beside it: two places for A/B
  comparisons and findings, and a per-night page nobody needs since runs start now.
- Remove the morning report's content entirely: the findings of scans, triages
  and retrospectives (REQ-025, REQ-028, REQ-029) would have no page.
- DORA metrics (deployment frequency, change failure rate, time to restore): the
  factory does not see deployments or production.
- Cost in money: a price per token differs per model and contract.

## Consequences

- One place to learn from the runs; the Implementation page stays a work list.
- The numbers cover all runs; a window (such as the last 30 days) may be needed
  once a team has months of runs (REQ-035 open question).
- The night still bounds how many runs start (REQ-003, REQ-004) and is still
  stored on each run.
