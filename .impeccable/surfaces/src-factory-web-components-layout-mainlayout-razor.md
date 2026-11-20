---
version: 1
slug: "src-factory-web-components-layout-mainlayout-razor"
primary_target: "src/Factory.Web/Components/Layout/MainLayout.razor"
related_targets: ["src/Factory.Web/wwwroot/app.css"]
---

# Operator UI (app shell and all pages)

Scope: the whole Blazor operator UI. Mode: Operate. Users: C# developers at a desk and on a workshop projector.
Redesign 2026-11-20: the user rejected the boxed, outlined, heavy-ruled look as old-fashioned; only the Künstl green is kept. Wanted: clean, modern, functional; light app with green accents; balanced density.

## Direction contract

THESIS: A night-shift handover sheet: every page answers "what is waiting, and what do I do next", one action per row. Refuses outlined boxes, 2px ink rules and tracked caps.
OWN-WORLD: Near-white canvas, a pale grey-green sidebar layer, white panels with 1px hairline borders and 10px radius; one sans (Geist) at a strict scale, Geist Mono for keys, commits and paths; Lucide line icons; green only for what you act on or what is done.
STORY: The developer sees at once how much waits and in which stage, clears it row by row, and trusts state labels.
FIRST VIEWPORT: Sidebar left (brand, Needs you, four stages with counts, utilities, demo/sign-in foot). Main: title with open-count pill, one-line lead, then the Needs-you panel: stage chip, mono key, summary, right-aligned action button; tickets table panel below.
FORM: Shift-handover log, candidate 4 of 7, seed f3b31d3c.
FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance

Raises: orienteering map, green reserved for the active leg (action, current page, done). Airport wayfinding, exactly one next action per row, sentence case, locked to the row's right edge. Variable-font specimen, hierarchy by size and weight alone, no boxes. Emigre specimen, one face across a strict 12/14/16/20/28 scale.

## Unresolved
- Stage pages are placeholders until milestones 5–7; their layouts inherit this system.
