# ADR-0072: Plan writing progress lives in memory

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-034

## Context

"Write plan" runs two agent sessions, research and then plan (REQ-034 AC1, ADR-0040). With a real
agent that takes minutes. The page waited on one blocking request and showed only a disabled
button: no step, no elapsed time, no way to cancel. A reload or a second page showed nothing at
all, and closing the page cancelled the request and with it the agent (the endpoint passed the
request's cancellation token on).

REQ-034 AC12 asks for the step, the time since writing started, a Cancel button, and progress that
survives a reload.

## Decision

- **A singleton `PlanWritings` holds the write in progress per ticket:** its step (waiting,
  research, plan), when it started, who started it, whether it rewrites a draft, and a
  cancellation source. It also keeps the reason the last write of a ticket failed until the next
  write starts. Nothing of it is stored in the database.
- **`PlanningService.WriteAsync` reports each step** to it; each change publishes the `plans`
  area on the change feed (REQ-030), so every open plan page reads `GET /api/plans/{key}` again.
  That response carries `writing` and `writeFailure`.
- **`POST /api/plans/{key}/write` stays one request that returns the plan**, as before, so the
  API and its callers keep their contract. It passes the application's stopping token instead of
  the request's: closing the page no longer stops the agent.
- **`POST /api/plans/{key}/write/cancel`** cancels the write. The write ends with a refusal that
  says so, the draft is left as it was, and the audit log records `plan.cancel`.

## Alternatives

- **A queued background job with its state in the database.** It would survive a restart of the
  backend, but it needs a table, a migration and a worker, for a state that lasts minutes. A write
  that a restart interrupts never saved anything, so the page simply offers "Write plan" again.
- **Streaming progress on the write request itself.** Only the page that clicked would see it, and
  a reload would lose it again.

## Consequences

- Any page shows the progress of a write, including one started elsewhere, and can cancel it.
- A restart of the backend forgets a write in progress and the last failure. The plan is saved only
  at the end of a write, so no half-written plan remains.
- With several backend instances the progress would be per instance; the factory runs one backend
  per installation.
