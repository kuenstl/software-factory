# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users
C# developers of a team running Jira Data Center, Bitbucket Data Center and TeamCity on-prem. First during the two-day workshop "Die eigene Software Factory", then in their daily work. They use the UI at a laptop at their desk; during the workshop the trainer also shows it on a projector to the room (confirmed 2026-11-20).

## Product Purpose
A small self-hosted orchestrator that runs AI coding agents against the team's own stack: refine Jira tickets into approved specs, plan unattended overnight agent runs, read their results and the factory's metrics, and review the resulting pull requests by risk. Success: the team keeps using it after the workshop, and every night's results are reproducible and reviewable.

## Positioning
The orchestrator is the only component that holds Jira, Bitbucket and TeamCity tokens; agents get a context bundle and a workspace, never tokens or push rights. Hidden acceptance scenarios score each run without the agent ever seeing them. Behaviour is changed through versioned files in `factory/`, not code.

## Operating Context
Workflow in four stages: refine a ticket (chat, EARS rules, spec, visible and hidden feature files) → plan the implementation (research, tasks sized and risk-tagged, five code checks, then a person approves, and approval starts the run; the Jira issue type picks the run type) → implementation: the latest unattended runs (status, failures by cause, scenario scores, guard rejections, tokens) → risk-based review board (hunks by tier, findings to post to Bitbucket). Supporting pages: station times (wait and work per station, the bottleneck), metrics (lead time, autonomy, cost and gates, each with a quality partner; A/B comparisons and findings, report runs with one button, the Prompt lab for A/B experiments), health and settings, audit log. Demo mode runs everything on a laptop with in-memory fakes.

## Capabilities and Constraints
- A SvelteKit single-page UI (`ui/`) over the .NET 10 backend's JSON API (ADR-0019, ADR-0028); one plain stylesheet `ui/src/styles/app.css`, no CSS framework.
- Must work at phone width and in light and dark themes.
- Windows authentication restricted to an AD group outside demo mode.
- UI language: English (confirmed 2026-11-20); code, docs and Jira field names are English too.
- Built milestone by milestone (docs/IMPLEMENTATION.md); several pages are placeholders until their milestone.

## Brand Commitments
Redesign confirmed by the product owner on 2026-11-20 (ADR-0011): the print-style Künstl look was rejected as old-fashioned; only the green stays.
- Keep: Künstl green #1f4d3a (deep #163a2b) for what you act on, where you are, and what is done; the factory mark (a white factory with a sawtooth roof and a chimney on a green tile, ADR-0041) as logo, favicon and app icon; stages numbered I–IV in workflow order.
- Wanted: clean, modern, functional; a light app with green accents (calm, like everyday developer tools); balanced density.
- Dropped: Josefin Sans, square-only corners, lattice bands, 2px ink rules, tracked uppercase labels.
- Voice: plain, concrete, no hype.

## Evidence on Hand
Demo data only: Jira project ACME with tickets ACME-101…108, repository ACME/thermostat (`samples/demo-repo`), canned FakeExecutor patches. No real customer data, metrics, testimonials or screenshots of production use; never fabricate them.

## Product Principles
1. The orchestrator holds the keys; nothing in the UI suggests an agent can push or merge.
2. Show state at a glance: what ran, what failed and why, what needs a human.
3. Every outbound action is explicit, attributable and audited.
4. Reproducible over clever: versions, commits and bundles are visible where decisions are made.
5. Readable for workshop participants who extend it.

## Accessibility & Inclusion
Readable on a projector from the back row: body text no smaller than 16px, strong contrast, state never encoded by colour alone.
