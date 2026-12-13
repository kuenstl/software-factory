# ADR-r9xf: The code seam names product code, and the step writer may rewrite the step definitions it shares state with

- **Status:** Proposed
- **Date:** 2026-12-13
- **Requirements:** REQ-qj87, REQ-012

## Context

Three runs of THERMOSTATDEMO-45 (the Boost button) in a row ended with every hidden scenario reading "needs the code
seam: Boost, EffectiveTarget, CurrentThermostat", although the agent's own `dotnet test` passed.

The hidden scenarios start with "a thermostat with a target of 20.0 °C", which the repository's `ThermostatSteps`
binds. That class keeps the thermostat in a private field. The generated steps for "Boost is pressed" need the same
thermostat, so the step writer named `ThermostatSteps.CurrentThermostat` in the code seam (ADR-phw6). The agent added it,
as the spec asked. Verification then put the step folder back to the base commit (ADR-0085), which removed the member
again, and the hidden steps did not build. No run could have passed. The message was no help either: it named every
member of the seam, not the one the compiler missed, and nothing said why it was missing.

## Decision

- **The seam is product code.** A seam entry whose type is declared in the test project (at the base commit, or in the
  generated files) is test code the agent's change cannot keep. The check against today's code gives such entries back
  to the step writer as a repair (REQ-qj87 AC15, AC18, with the same limit of two). If they are still there after the
  repairs, the hidden scenarios read "the code seam names test code" and do not count as running on today's code, so
  approval stays blocked.
- **The step writer may rewrite step definition files.** Besides its own generated file, it may return whole C# files in
  the test project's step folder: an existing one it changed (for example, to share the thermostat through a context
  class Reqnroll injects into both binding classes) or a new one. The factory stores them with the generated steps, writes
  them over the checkout after the step folder is put back, guards them against the patch and ships them in the pull
  request's second commit, exactly like the generated file. A path outside the step folder is not stored.
- **The message names what is missing.** A hidden scenario that needs the seam names only the seam members the compiler
  errors name, followed by those errors. After a run's patch, the same outcome reads "the patch does not provide the code
  seam", because the patch should have added it.
- **The failure says when a change did not count.** When a hidden scenario still needs the seam after the patch and the
  patch changed files in the step folder verification puts back, the failure names those files. The patch guard does
  not flag such a change: the implement-ticket prompt asks the agent to turn the visible scenarios into acceptance
  tests, whose bindings belong in that folder, so a flag fired on every run that followed it (THERMOSTATDEMO-49).

This amends ADR-phw6, which put the generated steps into one file and did not say where the seam may live.

## Alternatives

- **Generated steps in the factory's own project when they need private state.** No change to the repository's own
  steps, but a second Reqnroll project and a second copy of every phrase the repository already binds.
- **Keep the agent's change to the step folder.** The agent would change code that grades it (ADR-0085).
- **Reflection in the generated steps.** Brittle, and `steps.md` forbids it.
- **Only a better message.** The run would still fail every time; only the reason would be clearer.

## Consequences

- A draft whose seam names test code cannot be approved; **Write again** fixes it, usually without anyone reading code.
- The pull request's second commit may change an existing step definition file of the repository. Reviewers read it with
  the generated steps; both are a high-risk zone.
- A run that fails for want of the seam says which member the patch did not provide and, where the patch changed the
  step folder, which of its files verification put back.
