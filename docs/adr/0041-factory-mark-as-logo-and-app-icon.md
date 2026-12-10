# ADR-0041: A factory mark replaces the Gitterwerk lattice as logo, favicon and app icon

- **Status:** Accepted
- **Date:** 2026-12-09
- **Requirements:** REQ-016, REQ-017, REQ-020
- **Supersedes:** the mark in [ADR-0011](0011-clean-light-ui-with-green-accents.md)

## Context

ADR-0011 kept the Gitterwerk mark, a 3×3 lattice of white cells on a green
tile, as logo and favicon. The desktop app (ADR-0038) shipped a third drawing,
three bars on a green tile. The product owner found the lattice ugly ("the icon
with the dots") and asked for something that says factory, also as the app
icon on Ubuntu.

## Decision

- One mark everywhere: a white factory with a sawtooth roof, a chimney and a
  row of three windows, on the rounded Künstl-green (`#1f4d3a`) tile. It is one
  filled path on a 16×16 grid, so it still reads at favicon size.
- Where it lives: `ui/src/lib/components/FactoryMark.svelte` (the sidebar
  logo, renamed from `GitterwerkMark.svelte`), `ui/static/favicon.svg` and
  `desktop/src-tauri/icons/icon.svg`, the source of every desktop icon file.
  The app icon has a small margin around the tile, as desktop app icons do.
- The desktop bundle lists PNGs at 32, 64, 128, 256 and 512 px, so the .deb
  and the AppImage install sharp icons into the hicolor theme for the Ubuntu
  dock and app grid. Windows keeps `icon.ico`.
- The mark is our own drawing, not a Lucide icon, so it needs no notice.

## Alternatives

- Lucide's `factory` icon as the mark: it is a line icon drawn for 24px, and
  at 16px its thin strokes blur on the green tile.
- Keeping the lattice and only redrawing the desktop icon: two marks for one
  product.

## Consequences

The UI, the browser tab and the desktop app show the same mark. A rebrand per
customer still means swapping the tokens in the stylesheet and these three
SVGs, then regenerating the desktop icons as the comment in `icon.svg` says.
