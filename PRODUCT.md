# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users
C# developers of a team running Jira Data Center, Bitbucket Data Center and TeamCity on-prem. First during the two-day workshop "Die eigene Software Factory", then in their daily work. They use the UI at a laptop at their desk; during the workshop the trainer also shows it on a projector to the room (confirmed 2026-11-20).

## Product Purpose
A small self-hosted orchestrator that runs AI coding agents against the team's own stack: refine Jira tickets into approved specs, plan unattended overnight agent runs, read the morning report, and review the resulting pull requests by risk. Success: the team keeps using it after the workshop, and every night's results are reproducible and reviewable.

## Positioning
The orchestrator is the only component that holds Jira, Bitbucket and TeamCity tokens; agents get a context bundle and a workspace, never tokens or push rights. Hidden acceptance scenarios score each run without the agent ever seeing them. Behaviour is changed through versioned files in `factory/`, not code.

## Operating Context
Workflow in four stages: refine a ticket (chat, spec, hidden scenarios) → plan runs for the night (run type, prompt versions, A/B, budget) → morning report (status, failures by cause, scenario scores, guard rejections, tokens) → risk-based review board (hunks by tier, findings to post to Bitbucket). Supporting pages: health and settings, audit log. Demo mode runs everything on a laptop with in-memory fakes.

## Capabilities and Constraints
- Blazor Server (interactive server rendering) on .NET 10; one plain stylesheet `wwwroot/app.css`, no CSS framework.
- Must work at phone width and in light and dark themes.
- Windows authentication restricted to an AD group outside demo mode.
- UI language: English (confirmed 2026-11-20); code, docs and Jira field names are English too.
- Built milestone by milestone (docs/IMPLEMENTATION.md); several pages are placeholders until their milestone.

## Brand Commitments
Follow the company brand of Künstl (https://kuenstl.net, confirmed 2026-11-20), read from the live site on 2026-11-20:
- Colours: green #1f4d3a, green-deep #163a2b, green-mist #cfe0d6, green-tint #e9efeb, ink #141414, ink-rule #2e312f, stone #575c58, ash #c9cdca, paper #fff.
- Type: Josefin Sans (display, semibold/bold, uppercase tracked labels at 0.14em), Source Sans 3 (body).
- Marks: the "Gitterwerk" lattice (3×3 grid on green, last cell finished in green; favicon), lattice bands of 2–3px rules; square markers instead of bullets; 2px ink rules above list items; roman numerals I–IV for the four steps of a process.
- The site's voice: plain, concrete, no hype.

## Evidence on Hand
Demo data only: Jira project ACME with tickets ACME-101…104, repository ACME/thermostat (`samples/demo-repo`), canned FakeExecutor patches. No real customer data, metrics, testimonials or screenshots of production use; never fabricate them.

## Product Principles
1. The orchestrator holds the keys; nothing in the UI suggests an agent can push or merge.
2. Show state at a glance: what ran, what failed and why, what needs a human.
3. Every outbound action is explicit, attributable and audited.
4. Reproducible over clever: versions, commits and bundles are visible where decisions are made.
5. Readable for workshop participants who extend it.

## Accessibility & Inclusion
Readable on a projector from the back row: body text no smaller than 16px, strong contrast, state never encoded by colour alone.
