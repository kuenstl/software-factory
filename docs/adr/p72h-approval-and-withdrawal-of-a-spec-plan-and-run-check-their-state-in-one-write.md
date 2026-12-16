# ADR-p72h: Approval and withdrawal of a spec, plan and run check their state in one write

- **Status:** Accepted
- **Date:** 2026-12-16
- **Requirements:** REQ-034, REQ-002, REQ-004

## Context

ADR-ky3x and ADR-r836 let a person withdraw the approval of a plan and of a spec. Each withdrawal
checks what depends on it (a waiting or running run, an approved plan) and then writes. The checks
and the writes ran in different services, each with its own lock, and EF Core saves only the
columns that changed, so two of them could interleave:

- The night runner read a waiting run, asked source control for open pull requests, then saved it
  as running. A plan withdrawal in between cancelled the run, and the runner's save turned it back
  into a running run of a draft plan; or the withdrawal read the run as waiting after the runner
  had started it, and cancelled a running run.
- A plan approval did not check that its spec was still approved, and a spec withdrawal checked
  for an approved plan under another lock than the plan approval's. A withdrawn spec's plan could
  be approved and write its sub-issues.

## Decision

- **A run starts with a conditional update.** The night runner sets `Running` with one
  `UPDATE … WHERE Id = @id AND Status = 'Planned'` per due run, all in one transaction; a run it
  read as waiting that is no longer waiting is not started and not executed.
- **A withdrawal reads and writes in one SQLite transaction.** `BEGIN IMMEDIATE` (the default of
  `Microsoft.Data.Sqlite` for a non-deferred transaction) takes the database's write lock before
  the first read, so no other write commits between the checks and the write: the plan
  withdrawal's check for a running run and its cancelling of the waiting run, and the spec
  withdrawal's check for an approved plan and a run.
- **Plan approval and plan writing re-check the spec.** Both refuse a spec that is not approved
  before they start, and again in the transaction that saves the approval or the written plan.
- No concurrency token or row version: the states are few, the database is one SQLite file, and
  the conditional update and the short transaction say in the code what is checked.

## Alternatives

- **A row version (`[ConcurrencyCheck]`) on runs, plans and refinements.** Turns a lost race into a
  `DbUpdateConcurrencyException` everywhere those rows are saved, which every caller would have
  to handle; a migration for three tables.
- **One lock shared by the services.** Works in one process only, and the night runner would hold
  it across a network call.

## Consequences

- A plan withdrawal and the start of its run decide in one write; whichever commits first wins, and
  the other refuses or skips.
- Sub-issues are written over the network before the approval's transaction. A spec withdrawn while
  they are written leaves them in the tracker and the plan a draft; approving the plan again after
  the spec is approved again writes none twice (ADR-v4w9).
