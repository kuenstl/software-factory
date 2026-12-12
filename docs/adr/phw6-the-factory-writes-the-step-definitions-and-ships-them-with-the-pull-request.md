# ADR-phw6: The factory writes the step definitions and ships them with the pull request

- **Status:** Proposed
- **Date:** 2026-12-12
- **Requirements:** REQ-qj87, REQ-002, REQ-013, REQ-038

## Context

ADR-0085 grades hidden scenarios with the product repository's own Reqnroll step definitions and
leaves the steps for new behaviour to a person, on the base branch, before approval. In practice:

- A new feature always brings new phrases. ADR-0081 then blocks approval, and the draft can only
  say "write a binding" (ADR-64v9).
- A repository without Reqnroll, or without the configured test project, checks nothing at all:
  the check against today's code reports every scenario as "did not run", which blocked nothing,
  and verification ended with 0 of N hidden scenarios, as "Succeeded".
- A list of known phrases for the refinement agent does not help: a new feature's phrases are not
  in it.

The integrity rule of ADR-0085 stays: the agent that writes the change must not write or change
what grades it.

The team decided on 2026-12-12: the factory writes the missing step definitions during
refinement; the method signatures they call go into the spec as a code seam; the pull request
carries the feature files, the step definitions and, where needed, the test project.

## Decision

- **A step writer** (`IStepWriter`; Copilot with read-only tools, a fixed one in demo mode)
  writes step definitions for every step of the hidden and the visible scenarios (the pull request
  adds both) that the repository cannot bind, when the check
  against today's code runs and none are stored for the current hidden scenarios, and again on
  **Write again**. It reuses the repository's steps where they match, calls existing code where it
  can, and otherwise names the smallest new code it needs: the **code seam**.
- The steps are stored with the draft in the orchestrator, keyed by a hash of the hidden
  scenarios, and shown in the draft. Approving the draft approves them; there is no separate
  sign-off.
- **The code seam goes into the spec** ("Code seam"), so the agent adds exactly the methods the
  steps call. The hidden examples stay hidden.
- **The test project.** The configured Reqnroll project when it references Reqnroll; otherwise
  `Factory:Scenarios:FactoryProject` (`tests/Acceptance`), which an earlier factory pull request
  added or which the factory generates (xUnit v2, Reqnroll.xUnit 3.3.4, central package
  management off for the project).
- **Grading.** At the check and in verification, `AcceptanceSuiteWriter` writes the stored steps,
  the generated project and the hidden features into the checkout after the step folder is put
  back to the base commit (ADR-0085), over anything the patch put there. The patch guard rejects
  a patch that changes those paths.
- **Results.** Hidden scenarios that do not build only because seam code is missing "fail today:
  need the code seam": enough for a change of behaviour, a block for a refactoring. A stored check
  where nothing ran blocks approval ("The hidden scenarios run on today's code"); a run where
  nothing ran after the patch fails ("No hidden scenario ran").
- **The pull request** gets a second commit, "Acceptance scenarios for <key>", through the same
  audited push: visible and hidden feature files under `<project>/Features/<key>/` (without the
  `@factory-hidden` tag; a hidden one named `Hidden/<rule>-hidden.feature`, as a rule can have both and the two must build
  as separate Reqnroll classes), the
  step definitions and the generated project. Once merged, they are
  the repository's own steps for the next run (ADR-0085). The hidden examples become visible
  then, after the run they graded.
- This supersedes in ADR-0085 that "steps for new behaviour are written before the run, by a
  person", in ADR-0081 that a draft with an unbound step can only wait for a person, and in
  ADR-64v9 the manual guidance for unbound steps, which stays only for steps the writer could not
  write.

## Alternatives

- **Generated steps may only call existing code.** Every new feature would stay unbound until a
  person writes a stub; the gap this ADR closes.
- **The implementing agent writes the steps.** It would grade itself (ADR-0085).
- **Keep the generated files in the factory forever.** The repository would never own its
  acceptance tests, and every run would depend on the factory's copy.
- **One commit for patch and scenarios.** The agent's change and the factory's acceptance tests
  are reviewed differently (risk zones, REQ-010); two commits keep them apart.
- **A separate sign-off for the generated steps.** One more step in front of approval; the draft
  already shows them, and approval covers what the draft shows.

## Consequences

- No hand-written bindings before approval for most features; a repository without Reqnroll
  gets an acceptance project with its first factory pull request.
- The agent must implement the seam as named; a different name fails the hidden scenarios. The
  spec says so.
- The generated project is not in the repository's solution; a person adds it after the merge if
  the team's test command should run it.
- The step writer is one more agent call per check (only when the hidden scenarios changed).
- Reviewers read generated C# in the pull request's second commit; it is a high-risk zone
  (`factory/risk-zones.yaml`).
