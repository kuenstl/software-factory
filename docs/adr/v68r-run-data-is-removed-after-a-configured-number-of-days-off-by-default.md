# ADR-v68r: Run data is removed after a configured number of days, off by default

- **Status:** Accepted
- **Date:** 2026-12-16
- **Requirements:** REQ-h8t7, REQ-j3p3, REQ-011, REQ-006

## Context

Every run writes a context bundle (folder and zip), a trajectory and an evidence bundle into the data folder. Nothing removed them; REQ-j3p3 left the question open ("How long are evidence bundles kept, and may they be deleted with their run?"). The factory runs on one laptop or one server, every night, so the folder only grew.

The evidence bundle is what a reviewer or auditor checks a run with. How long a team must keep it depends on the team, and the factory cannot know it.

## Decision

One setting, `Factory:Retention:Days`, default 0. With 0 nothing is removed, as before. With a number above 0 the scheduler's host removes, at start and then every hour, the context bundle, the trajectory and the evidence bundle of every run that ended more than that many days ago.

The run and its result stay in the database, with the evidence bundle's SHA-256 and a new `Run.DataRemovedAt`. The removal is audited (`run.data.remove`) with the hash. The run's page says the files were removed and when.

The setting is a host setting (`Factory:`), not a file in `factory/`: it is about this machine's disk, not about how the agents work.

## Alternatives

- **A default of 90 days.** It would stop the growth without anyone acting, but it would delete audit evidence on a team that never decided to. Off by default changes nothing for an existing installation.
- **Keep the evidence bundle longer than the bundle and trajectory.** The evidence zip already holds both, so it is the compact copy. Two settings are more to explain, and REQ-j3p3 AC9 already says the evidence bundle lives as long as the context bundle. A team that wants evidence for longer sets a longer time or copies the folder.
- **Remove the run from the database too.** The lists, the metrics and the station times count runs; removing rows would change past numbers.
- **A size limit instead of days.** Harder to predict which run goes, and an auditor asks "how long", not "how many gigabytes".
- **A setting in `factory/budgets.yaml`.** It would be versioned with the team's configuration, but two hosts of the same repository (a laptop and a server) may need different times.

## Consequences

- A team must set the time itself; with the default the folder still grows. The health page does not show its size yet (REQ-h8t7 open question).
- After the time, a run cannot be replayed from its bundle and its evidence cannot be downloaded or checked; only the recorded hash is left.
- The stores gained a `Remove` each; the run has one more column (migration `RunDataRemoved`).
