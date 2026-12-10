# ADR-0011: A clean, light UI with green accents replaces the print-style brand look

- **Status:** Accepted; mark superseded by ADR-0041
- **Date:** 2026-11-20
- **Requirements:** REQ-016, QUAL-009
- **Supersedes:** [ADR-0009](0009-ui-in-the-company-brand.md)

## Context

The product owner reviewed the UI built under ADR-0009 and rejected it.
They found the outlined boxes, buttons and heavy rules "horrible" and the look
"old-fashioned". Only the Künstl green is to be kept. They asked for "clean,
modern, functional": a light app with green accents and balanced density that
still reads on a workshop projector.

## Decision

- Kept from ADR-0009: the Künstl green `#1f4d3a` (primary actions, the current
  page, done states), the Gitterwerk mark (now on a rounded tile), the "Needs
  you" overview (REQ-016), stages I–IV, English copy and self-hosted fonts.
- Dropped: Josefin Sans and Source Sans 3, square-only corners, the lattice
  band, 2px ink rules, tracked uppercase labels and the green rail.
- Type: **Geist** and **Geist Mono** (OFL) are self-hosted in
  `wwwroot/fonts`, taken from the Fontsource packages
  `@fontsource-variable/geist` 5.2.8 and `geist-mono` 5.2.7. Mono is used only
  for ticket keys, commits, paths, audit actions and times.
- Icons: Lucide line icons (ISC), copied as paths into `Shared/Icon.razor`.
  There is no icon font and no package dependency.
- Layout: a light sidebar beside one working column; white panels with 1px
  borders and 12px radius hold lists and tables. On narrow screens the sidebar
  becomes a top bar.
- Still one plain stylesheet, no CSS framework. Light and dark themes come
  from the same tokens at the top of `app.css`. The built system is described
  in `DESIGN.md`.

## Alternatives

- Refining the ADR-0009 look (thinner rules, softer boxes): rejected, because
  the owner rejected the look itself, not its details.
- A green sidebar or a green header band: offered; the owner chose a light
  app with green accents.
- A component library (MudBlazor, Fluent UI Blazor): more to learn and to
  override for workshop participants.

## Consequences

The UI now looks like the developer tools participants use every day, and
green keeps its meaning (act here, you are here, done). A rebrand per customer
still means swapping the tokens at the top of `app.css` and the mark in
`GitterwerkMark.razor`. Geist is a common face; the brand lives in the green
and the mark, not in the type.
