# ADR-t6ss: Round tabs without state marks

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-002 (AC16)
- **Supersedes:** the state mark of ADR-0074's first decision (the rest of ADR-0074 stands)

## Context

ADR-0074 labelled each tab of a grilling round with its short title and a mark for its state: a
filled check when chosen, a dash when left open, a hollow box when nothing is chosen yet. Since a
question with a recommendation starts with it chosen (REQ-002 AC16), a round almost always opens with
a check on every tab. The marks read as checkboxes the developer should tick, they say nothing the
developer did not already see, and they crowd the titles. The product owner decided on 2026-12-12,
after a design critique, to remove them.

## Decision

A round's tabs show only the question's short title. The selected tab keeps its underline and bold
title. The state (answered, left open, no answer yet) stays in each tab's accessible name, so a screen
reader still hears it, and Send answers stays disabled until every question has a choice.

## Alternatives

- **Keep a mark only for "no answer yet".** A dot on the tabs still waiting would point at what blocks
  Send. Not taken for now: only a question without a recommendation starts empty, and the panel says so
  when the tab is opened. Revisit if developers miss which question holds up Send.
- **Keep the marks but restyle them.** Any square mark before a tab title still reads as a checkbox.

## Consequences

The tab row is quieter and the titles carry it. A sighted developer no longer sees at a glance which
questions are left open or unanswered; they see it on the tab's panel and in the sent answer.
