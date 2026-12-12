# ADR-0080: Run progress lives in memory

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-006, REQ-030

## Context

A run with a real agent takes many minutes. Its page (REQ-006 AC9) said only "The run has not
ended … This page shows what it did once it ends": no step, no elapsed time, nothing of what the
agent does. The executors already build the trajectory line by line while the agent works, but hand
it over only in the `ExecutionResult` at the end, and REQ-030 left "live progress inside a run" out
of scope.

## Decision

- **`IExecutionProgress` in Core** is the port an executor reports to while it works: the phase in
  words, each trajectory line as it is written, and the tokens so far. `IExecutor.ExecuteAsync`
  takes it; an extension method passes a no-op for callers that show nothing. It is display only:
  the `ExecutionResult` stays the run's record.
- **A singleton `RunProgress` holds the progress of the runs going now**, as `PlanWritings` holds a
  plan write's (ADR-0076): phase, when it and the run started, tokens, the last 200 trajectory
  lines (cut like the stored ones) and their count. Nothing of it is stored in the database. The
  night runner starts it when a run starts, reports its own phases around the executor's (bundle,
  source mirror, patch guard, verification, publishing) and ends it once the run's end is stored.
- **A new change-feed area, `progress`** (REQ-030), is announced on every change of phase at
  once, and for lines and tokens at most once a second, so a busy agent does not make every page
  read again and again. Only the run's page depends on it; the lists keep `runs`.
- **`GET /api/runs/{id}` carries `progress`** while the run runs. The page shows it and reads it
  again on each announcement.
- **Executors report what they have:** the Copilot SDK and Claude executors every line as it is
  written; the build-agent executor its phases (queued, running) and the orchestrator's notes,
  because the agent's trajectory arrives with the build's artifacts; the FakeExecutor replays its
  canned trajectory, one line per `Factory:DemoRunStepDelay` (1 s in the demo, 0 in tests and e2e).

## Alternatives

- **Writing the trajectory to its file as it comes and reading the file.** It would survive a
  restart, but a restart ends the run anyway (REQ-004 business rule), and the file would be written
  by the executor's threads while the page reads it.
- **Streaming the lines themselves over the event stream.** REQ-030 keeps data off the stream; the
  page reads through the API, with its usual sign-in and DTOs.

## Consequences

- A running run's page shows what it is doing, live, also on a second machine of a team server.
- A restart of the backend forgets the progress; the recovery ends such runs as interrupted, and
  until then their page says the progress is lost.
- With several backend instances the progress would be per instance; the factory runs one backend
  per installation.
