# ADR-38wx: Find unbound steps from the step definitions' expressions while the code seam is missing

- **Status:** Proposed
- **Date:** 2026-12-13
- **Requirements:** REQ-qj87

## Context

The check against today's code (REQ-002 AC22) found steps without a step definition only through Reqnroll: a scenario
whose run reported "No matching step definition found" was unbound and blocked approval (ADR-0081). For new behaviour
the generated steps call the code seam (ADR-phw6), so the hidden scenarios do not build on today's code, and every
scenario read "needs the code seam". Without a build, Reqnroll says nothing about undefined steps. A real run of
THERMOSTATDEMO-37 (the Boost feature) showed the cost. The step writer took "a thermostat with a set target of 20 °C"
as covered by the repository's `^a (?:thermostat with a )?target of … °C$`, so the draft passed every ready check.
Then the agent added the seam, the scenarios built, and the run failed with "No binding for the step".

## Decision

When the scenarios do not build only for want of the seam, `StepDefinitionScan` reads the expressions of the
`[Given]`, `[When]`, `[Then]` and `[StepDefinition]` attributes in the test project's C# files: the repository's step
definitions at the base commit and the stored generated ones. It matches each hidden step against them as Reqnroll
does. A regular expression is anchored at both ends and matched culture-invariantly and case-sensitively. Otherwise
it is a cucumber expression, chosen by Reqnroll's own `CucumberExpressionDetector` rules. A scenario with a step that
nothing matches is unbound (REQ-qj87 AC17). The check sends such steps back to the step writer, as it already does with
compiler errors (ADR-5qcp), at most twice in all (AC18).

The scan errs towards "bound". An expression it cannot read matches every step: a method-name binding, a constant
from another file, a concatenation, or an alternative (`a/b`) in a cucumber expression. Such a gap can still let an
unbound step through to the run, as before. It never blocks a draft whose steps Reqnroll would bind.

## Alternatives

- **Build against stubs of the seam.** Generating empty members for the seam would let Reqnroll itself report undefined
  steps. But the seam is a list of signatures in prose; turning it into compilable stubs on any type of any repository
  is far more fragile than reading attribute strings.
- **Run Reqnroll's dry-run or binding discovery.** It needs a built assembly as well.
- **Trust the step writer.** That is what failed.

## Consequences

- A near-miss phrase now shows on the draft ("No binding for the step: …") and is usually repaired before anyone sees it.
- The scan is a second reading of Reqnroll's matching rules (`docs/api-notes/reqnroll.md`). Custom parameter types in
  cucumber expressions match anything, and `[Given]` matches a `When` step here. Both make it more lenient than
  Reqnroll, never stricter.
