# ADR-0009: The UI follows the Künstl brand, with self-hosted fonts and a "Needs you" overview

- **Status:** Superseded by ADR-0011
- **Date:** 2026-11-20
- **Requirements:** REQ-016, QUAL-009

## Context

The first UI shell looked generic and dated ("looks like 2010"). The product
owner asked for the company brand (kuenstl.net), English copy, and use at a
desk and on a workshop projector, and chose an overview that leads with what
needs a person.

## Decision

- Colours, type and forms come from kuenstl.net as read on 2026-11-20 and
  recorded in `PRODUCT.md`; the built system is described in `DESIGN.md`
  (and `.impeccable/design.json`).
- Josefin Sans and Source Sans 3 (OFL) are **self-hosted** in
  `wwwroot/fonts`, taken from the Fontsource packages on npm; the orchestrator
  runs on-prem and must not depend on a font CDN.
- Navigation is a green rail with the four stages I–IV and their open
  counts; the overview is the "Needs you" inbox (REQ-016). The rules that
  decide an item are a pure function in `Factory.Core/Domain/Attention.cs`.
- Still one plain stylesheet, no CSS framework; light and dark themes from
  the same tokens.

## Alternatives

- Two other structures were offered (a night band with stage tabs; a ticket
  list with detail pane); the product owner chose the inbox.
- Google Fonts links: simpler, but a network dependency the Windows VM may not have.
- A component library (MudBlazor, Fluent UI Blazor): more to learn and override
  for participants, and it would fight the brand's square forms.

## Consequences

A rebrand per customer means swapping the tokens at the top of `app.css` and
the mark in `GitterwerkMark.razor`. New pages use the classes listed in `DESIGN.md`.
