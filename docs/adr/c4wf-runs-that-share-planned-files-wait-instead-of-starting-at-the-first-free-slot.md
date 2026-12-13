# ADR-c4wf: Runs that share planned files wait instead of starting at the first free slot

- **Status:** Accepted
- **Date:** 2026-12-13
- **Requirements:** REQ-bzw6, REQ-004, REQ-034

## Context

REQ-004 AC4 starts every planned run at the first tick with a free slot (ADR-0040). With
`maxParallelRuns` above one, two tickets whose plans change the same files run side by side,
both branch from the same main, and the second pull request to merge conflicts. Agent pull
requests conflict with main about one time in three, and conflicts cluster in shared files
such as `Program.cs` or the EF model snapshot (workshop slides "Why agent PRs collide" and
"Schedule runs by the files they touch"). Every approved plan already names the files of each
task (REQ-034 AC2), so the factory knows the overlap before a run starts.

## Decision

- **A planned run waits** while another ticket's run whose approved plan shares a file is
  running, has an open factory pull request, or was planned before it and is itself waiting.
  The last case keeps the planned order inside one group of overlapping runs.
- **Runs of the same ticket never wait for each other**: an A/B experiment group compares
  prompt versions of one plan on purpose. Review fix runs and runs without a plan (report
  runs) never wait.
- **Paths are compared exactly** after removing a leading `./` and using `/`: the files the
  plan names, nothing derived from them.
- **Why a run waits is kept in memory** and shown on the run's page; it is worked out again at
  every tick, so nothing is stored (like the plan-writing progress, ADR-0076).
- **The rule is a switch**, `night.waitForSharedFiles` in `budgets.yaml`, off by default. A team
  that runs several tickets a night turns it on. The demo night keeps it off: it runs ACME-101
  and ACME-102, which both change `Thermostat.cs`, side by side to show the patch guard and
  the A/B comparison in one night.
- **When the open pull requests cannot be listed**, the scheduler leaves them out for that
  tick and logs it: a failing Bitbucket or GitHub must not stop runs that share nothing.

## Alternatives

- **Waves planned ahead** (contracts first, then disjoint tickets, then overlapping ones):
  needs a planner over all of tonight's tickets and a contract task of its own; the waiting
  rule gives the same order for the shared files without a new planning step.
- **Waiting only for running runs**: cheap, but the second run would still branch from a main
  without the first change, so it would still conflict.
- **Rebasing the second run after the first merges**: the factory never rewrites a pushed
  branch and does not resume runs (REQ-003 business rules).

## Consequences

- REQ-004 AC4 now reads "the first tick with a free slot, unless REQ-bzw6 holds it back"; with the switch off nothing changes.
- A run can wait for a long time behind a pull request nobody merges. The run page names the
  pull request, so the team merges, declines or cancels; the factory starts nothing by itself.
- Plans that name files too broadly make more runs wait; the plan review shows the files.
