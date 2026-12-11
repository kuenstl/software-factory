# ADR-0051: EARS rules, and visible and hidden feature files

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-038, REQ-002, REQ-011, QUAL-002, QUAL-004

## Context

Station 1 of the workshop teaches "EARS states the rule, Gherkin shows an example": a rule is
one sentence in one of five EARS patterns, and each rule has one or more Given/When/Then
scenarios. The agent writes failing tests from the visible scenarios; the team keeps one or
two back as hidden scenarios that score the run.

The factory did it differently. A rule was a free-text name. Every example became a hidden
scenario (one `.feature` file per rule), and the spec listed the same examples as bullets, so
they reached the bundle, the Jira comment and the sub-tasks anyway. The agent never got a
feature file, and `BundleValidator` refused any.

## Decision

- **A rule is `<name>: <EARS sentence>`.** `EarsRequirement` recognises the pattern by the
  sentence's first word (The, When, While, If … then, Where; While with When is complex) and
  demands "shall". The rules step refuses a line that is not EARS, as the examples step
  refuses an example that is not Given/When/Then. The name stays: it names the feature file,
  the sub-task and the plan's rule references.
- **Examples are split, per example, into visible and hidden.** `RuleAnswer.Hidden` holds the
  indexes of hidden examples. Building the draft hides the last example of every rule with two
  or more; the developer changes that in the draft. Each rule gets a visible feature file and,
  when it has hidden examples, a hidden one of the same name.
- **Only visible examples leave the orchestrator.** The spec names each rule's EARS sentence,
  pattern and visible feature file, never an example. Sub-tasks name the rule and its file.
  The Jira comment appends the visible feature files. The bundle carries them in `features/`;
  the validator allows `.feature` files only there and still refuses any hidden text.
- **Highlighting stays our own tokenizer** (ADR-0026): `highlightSentence` adds Gherkin and
  EARS keywords for prose lines; it returns text pieces, never HTML.

## Alternatives

- **EARS as a suggestion only:** the agent proposes EARS but free text passes. Rejected: the
  Definition of Ready is code, and a rule that is not checked drifts back to a name.
- **Hide whole rules instead of examples:** simpler data, but a hidden rule is a rule the agent
  never hears of, which is a spec gap, not a holdout.
- **Keep the examples in the spec and strip hidden ones on write:** the spec is edited text;
  hiding an example later would have to rewrite it. Pointing at the feature files keeps the
  spec stable.

## Consequences

The agent finally gets scenarios to turn into failing tests, and hidden scenarios are hidden
from Jira as well. Refinements drafted before this decision miss the EARS check until they
are started over; approved ones keep working (their hidden files stay, they have no visible
ones). A rule with a single example cannot be hidden, so a ticket whose rules each have one
example has no holdout until the developer adds a second example.

The check against today's code (ADR-0050) runs the hidden scenarios only. Its stored hash
covers the hidden set, so hiding or showing an example makes an earlier check stale. The demo
ticket ACME-101 holds back one example per rule (05:59 by night, 06:00 by day), so the check
shows one rule that fails today and one that already holds.
