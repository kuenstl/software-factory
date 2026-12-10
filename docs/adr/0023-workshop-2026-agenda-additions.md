# ADR-0023: Additions for the 2026 workshop agenda

- **Status:** Accepted; the morning report superseded by ADR-0043
- **Date:** 2026-11-25
- **Requirements:** REQ-021, REQ-022, REQ-023, REQ-024, REQ-025, QUAL-001, QUAL-005

## Context

The 2026 agenda of the two-day workshop ("AI Software Factory") has every team take one real
feature and one refactoring through all stations of the factory, on the team's own Jira,
Bitbucket and TeamCity. It also names topics the brief (`docs/IMPLEMENTATION.md`) does not
cover: autonomy levels, time per station and the bottleneck, and a nightly tech-debt scan.
A comparison of the agenda with the repository found these gaps:

- Runs could not start from the real repository: only demo mode had a source mirror (RISK-005).
- No run type and no demo ticket for a refactoring, and a demo repository too small to refactor.
- No time per station, so the "complete factory run" block cannot name its bottleneck.
- No tech-debt scan.
- No notion of an autonomy level.

`docs/requirements/README.md` allows behaviour beyond the brief only with a recorded decision.
This is that decision.

## Decision

Each addition takes the simplest form that serves the agenda block:

1. **Source mirror (REQ-021).** Outside demo mode, `BitbucketSourceMirror` keeps a git working
   copy in `<DataDirectory>/mirror`. Before each run and review it fetches the base branch with
   the orchestrator's Bitbucket token (the token reaches git only through `GIT_CONFIG_*`, as for
   pushing), checks it out detached and removes everything else in the folder. Executors,
   verification and the Copilot refinement agent read that folder and never need a token. Git
   runs with the ADR-0017 settings, in the mirror and in the pusher. The production mode itself
   still waits for Windows authentication and the secret providers (milestone 9).
2. **Refactoring runs (REQ-022).** A `refactor` run type whose definition of done is
   "behaviour unchanged": existing tests stay as they are and characterisation tests come
   first. The demo repository gets a `HeatingSchedule` without tests and the demo Jira a
   refactoring ticket for it, with a canned patch for the FakeExecutor.
3. **Time per station (REQ-023).** Derived from timestamps the factory already stores
   (refinement, planning, the run, the review); nothing new is measured. Work and waiting are
   shown apart, as in the value stream map of day 1; the bottleneck is the station with the
   longest median lead time.
4. **Autonomy levels (REQ-024).** Each run type declares how far the factory may take a run on
   its own: `report` (no change to the code, findings only), `branch` (a verified branch, no
   pull request) or `pull-request` (today's behaviour and the default). There is no level
   above that: auto-merge stays out of scope.
5. **Tech-debt scan (REQ-025).** A `tech-debt-scan` run type at autonomy `report`. It reads
   the repository and reports findings; the morning report lists them as candidates for new
   tickets. Like every run it is planned for a ticket (a standing one in the demo Jira); a
   report-level run does not need an approved refinement.

## Alternatives

- **Demo mode only for the workshop, no production mirror.** Less work, but then no team
  takes a real feature of its own code through the factory, which is the point of day 2.
- **A bare mirror.** Clones work from one, but the refinement agent reads files from the
  folder; a working copy serves both.
- **Measuring every station with new timers.** More exact, but the stored timestamps answer
  the workshop's question (where does the time go) without new state.
- **Numbered autonomy levels (0–5) as in the theory input.** The numbers differ between
  sources; three named levels that map to what the factory actually does are easier to read
  in `run-types.yaml`.
- **A scan without a ticket, started by the scheduler every night.** Runs, bundles and the
  morning report all hang off a ticket; a standing ticket keeps one code path. A recurring plan
  is left for later.

## Consequences

- `BitbucketClient` and `GitCliPusher` share `GitRunner`; every git call of the connectors runs
  no hooks.
- Anything a person leaves in `<DataDirectory>/mirror` is deleted on the next refresh.
- `run-types.yaml` has a new optional key, `autonomy`. Existing run types keep their behaviour.
- Station times are only as good as the timestamps: a refinement approved in a meeting long
  after the chat counts as refinement time.
