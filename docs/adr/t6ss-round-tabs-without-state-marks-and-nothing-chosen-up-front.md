# ADR-t6ss: Round tabs without state marks, and nothing chosen up front

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-002 (AC16)
- **Supersedes:** the state mark of ADR-0074's first decision; "the recommendation stays first and chosen" of ADR-k2d5 and REQ-002 AC16's decision of 2026-12-11 that a question with a recommendation starts with it chosen (the rest of both ADRs stands)

## Context

ADR-0074 labelled each tab of a grilling round with its short title and a mark for its state: a
filled check when chosen, a dash when left open, a hollow box when nothing is chosen yet. Since a
question with a recommendation started with it chosen (REQ-002 AC16, ADR-k2d5), a round almost always
opened with a check on every tab. The marks read as checkboxes the developer should tick, and with
every recommendation chosen up front a round could be sent without reading a single question: one
click accepted decisions nobody looked at. The product owner decided on 2026-12-12, after a design
critique, to remove the marks and to make the developer pick each answer.

## Decision

- **Tabs show only the title.** The selected tab keeps its underline and bold title. The state
  (answered, left open, no answer yet) stays in each tab's accessible name, so a screen reader still
  hears it.
- **Nothing starts chosen.** The recommendation stays the first option and stands out before it is
  picked: a Künstl Green border and its "Recommended" label in Accent Text, on Panel White. Picked, it
  fills Green Wash with a check, like any chosen option.
- **A pick moves on.** Picking the recommendation, an alternative or Leave open shows the next question
  without an answer; after the last one, the focus moves to Send answers. Send answers stays disabled
  until every question has a choice. Move on still leaves the whole round open in one click.

## Alternatives

- **Keep a mark only for "no answer yet".** A dot on the tabs still waiting would point at what blocks
  Send. Not taken for now: a pick moves to the next question without an answer by itself, so the
  developer is led through them. Revisit if developers miss which question holds up Send.
- **Keep the recommendation chosen up front.** One click for a round the developer agrees with, but
  also one click for a round nobody read.

## Consequences

A round of n questions the developer agrees with takes n picks (the key 1 n times) and Send, not one
click. Each decision in the spec was looked at. A sighted developer no longer sees at a glance which
questions are left open or unanswered; they see it on the tab's panel and in the sent answer.
