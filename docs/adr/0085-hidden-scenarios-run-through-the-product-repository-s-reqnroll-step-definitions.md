# ADR-0085: Hidden scenarios run through the product repository's Reqnroll step definitions

- **Status:** Proposed; "steps for new behaviour are written before the run, by a person" superseded by ADR-phw6
- **Date:** 2026-12-12
- **Requirements:** REQ-013, REQ-002, REQ-027

## Context

The hidden scenarios are turned into tests through step bindings. Until now the only bindings
were `DemoThermostatBindings`, regular expressions with C# snippets compiled into the factory
(ADR-0013). Real mode verified every repository with them (ADR-0033), so a customer
repository's hidden scenarios failed with "No binding for the step" whatever the agent did
(RISK-011, REQ-013 open question). Adding a phrase meant a factory release, and the snippets
called the product's code from outside its repository: a renamed method broke them only at night.

The bindings belong next to the code they call. .NET teams already have a step-definition
language for Gherkin: Reqnroll (the factory's own acceptance tests use it, ADR-0005).

The agent must not grade itself. If the step definitions came from the agent's patch, it could
make `Then the boost is active` check nothing.

## Decision

- The hidden scenarios of a repository run through **its own Reqnroll step definitions**: a test
  project with `Reqnroll.xUnit` (`Factory:Scenarios:Project`) and a folder of `[Binding]` classes in
  it (`Factory:Scenarios:Steps`). Setup for an existing project: `docs/reqnroll-scenarios.md`.
- The runner (`ReqnrollScenarioRunner`) writes each hidden feature, tagged `@factory-hidden`, into
  its own folder under `<Project>/FactoryHidden/`, and runs
  `dotnet test <Project> --filter Category=factory-hidden` with a TRX logger. It maps each result
  back to its scenario by the folder (the generated class's namespace) and the scenario title, or
  the outline row's `__pickleIndex` (`docs/api-notes/reqnroll.md`).
- **The step definitions are those of the base commit.** Before it runs, the runner puts the
  `Steps` folder back to `HEAD` (the base commit in verification and in the check against today's
  code) and removes what the patch added there. A patch that changes the folder is also a
  high-risk zone for the review (`factory/risk-zones.yaml`).
- A step Reqnroll reports as undefined ("No matching step definition found") makes its scenario
  unbound (`Unbound`, ADR-0081), with the message "No binding for the step: …". Scenarios that do
  not build run nothing and are not unbound: without a build Reqnroll cannot tell.
- So **steps for new behaviour are written before the run**, by a person, on the base branch:
  together with the smallest API they call (a stub that throws), so that the base commit builds
  and the hidden scenarios fail today (ADR-0050). The check against today's code shows whether
  they do.
- `Factory:Scenarios:Runner` is `Reqnroll` by default. `StepBindings` keeps the old runner with
  the demo bindings for now; it is to be removed once nothing needs it.
- The demo repository gets `Reqnroll.xUnit` in its existing test project and the steps of the
  demo bindings in `tests/Acme.Thermostat.Tests/Steps/`.

## Alternatives

- **Keep bindings in the factory, one set per repository.** A factory release for every new
  phrase, and the code they call lives elsewhere.
- **A factory binding file in the product repository** (regex → C#, the shape of the demo
  bindings). A second step-definition language next to the one .NET teams already know.
- **Let the agent write the steps for new behaviour.** It would grade itself; reviewers would have
  to read every step for a check that means anything.
- **A separate specs project.** Possible (`Project` may name one), but adding the package to the
  existing test project is one line and keeps one test run.

## Consequences

- RISK-011 is addressed: a repository with Reqnroll steps verifies against its own vocabulary.
- A ticket with new behaviour needs a small commit before approval: the steps and a stub API.
  ADR-0081 already refuses approval while a checked scenario has an unbound step.
- The runner depends on how Reqnroll's xUnit generator names tests (version 3.3.4 checked); a
  name it cannot map counts as "no result", not as passed.
- Verification builds the product's test project once more for the hidden scenarios, as before.
