---
name: Software Factory
description: The factory's operator UI in the Künstl brand.
colors:
  green: "#1f4d3a"
  green-deep: "#163a2b"
  mist: "#cfe0d6"
  tint: "#e9efeb"
  ink: "#141414"
  stone: "#575c58"
  ash: "#c9cdca"
  paper: "#ffffff"
  critical: "#a8261d"
  critical-band: "#fbe9e7"
  warning: "#8a5a00"
  dark-ground: "#0f1311"
  dark-band: "#16201b"
  dark-text: "#e7ece9"
  dark-muted: "#a5b0aa"
typography:
  display:
    fontFamily: "Josefin Sans, Avenir Next, Century Gothic, sans-serif"
    fontSize: "2.25rem"
    fontWeight: 700
    lineHeight: 1.15
    letterSpacing: "-0.01em"
  heading:
    fontFamily: "Josefin Sans, Avenir Next, Century Gothic, sans-serif"
    fontSize: "1.6rem"
    fontWeight: 700
    lineHeight: 1.15
  label:
    fontFamily: "Josefin Sans, Avenir Next, Century Gothic, sans-serif"
    fontSize: "0.8rem"
    fontWeight: 600
    letterSpacing: "0.14em"
  body:
    fontFamily: "Source Sans 3, Segoe UI, system-ui, sans-serif"
    fontSize: "1.0625rem"
    fontWeight: 400
    lineHeight: 1.55
  code:
    fontFamily: "ui-monospace, Cascadia Mono, Consolas, monospace"
    fontSize: "0.86em"
rounded:
  none: "0"
spacing:
  row: "16px"
  section: "40px"
  rail: "248px"
components:
  button:
    textColor: "{colors.ink}"
    typography: "{typography.label}"
    rounded: "{rounded.none}"
    padding: "9px 18px 6px"
    height: "44px"
  button-hover:
    backgroundColor: "{colors.ink}"
    textColor: "{colors.paper}"
  button-primary:
    backgroundColor: "{colors.green}"
    textColor: "{colors.paper}"
    typography: "{typography.label}"
    rounded: "{rounded.none}"
  button-primary-hover:
    backgroundColor: "{colors.green-deep}"
  rail:
    backgroundColor: "{colors.green}"
    textColor: "{colors.mist}"
    width: "{spacing.rail}"
  rail-item-active:
    backgroundColor: "{colors.green-deep}"
    textColor: "{colors.paper}"
  stage-numeral:
    rounded: "{rounded.none}"
    size: "36px"
    typography: "{typography.label}"
  count:
    backgroundColor: "{colors.paper}"
    textColor: "{colors.green}"
  notice:
    backgroundColor: "{colors.tint}"
    textColor: "{colors.ink}"
---

# Design System: Software Factory

## Overview

The operator UI of the Software Factory, built in the Künstl brand (kuenstl.net). It is a working screen for developers at a desk and on a workshop projector: a green rail that names the four stages of the factory's work, and one working column that leads with what needs a person. The brand lends type, palette, square forms and its lattice; layout, navigation and controls are the ordinary web ones.

Key characteristics: square corners everywhere; 2px ink rules open and close lists and tables; square markers instead of bullets; roman numerals I–IV for stages; Josefin Sans for headings and tracked uppercase labels, Source Sans 3 for reading.

## Colors

### Primary
- **Künstl green** `#1f4d3a`: the rail, primary buttons, filled state markers. **Green deep** `#163a2b`: the active rail item, primary hover.

### Secondary
- **Mist** `#cfe0d6`: text and lattice lines on green; links in dark mode. **Tint** `#e9efeb`: notice bands.

### Neutral
- **Ink** `#141414` (text, rules), **Stone** `#575c58` (secondary text, labels), **Paper** `#ffffff` (ground). Dark mode: ground `#0f1311`, band `#16201b`, text `#e7ece9`, muted `#a5b0aa`; the rail stays green-deep.

### State
- **Critical** `#a8261d` on `#fbe9e7` for an invalid configuration and failed runs; **warning** `#8a5a00` for degraded states. Only where they carry meaning, always with a text label.

### Named Rules
- **The Rail Owns the Green.** Large green fields are the rail and primary actions; the working column stays paper.
- **No State by Colour Alone.** Every marker is a square plus its name.

## Typography

- **Display** Josefin Sans 700, 2.25rem, page titles. **Heading** 700, 1.6rem, section titles; 1.1rem for inbox subjects and keys.
- **Label** Josefin Sans 600, 0.8rem, uppercase, 0.14em tracking: table headers, buttons, tallies, the demo-mode marker.
- **Body** Source Sans 3 400, 17px, line-height 1.55, so it reads on a projector. Lead paragraphs 1.25rem in stone.
- **Code** system monospace for paths, commit ids and audit actions; it may break anywhere so long paths never widen a page.
- Both faces are self-hosted from `wwwroot/fonts` (OFL); the orchestrator needs no internet.

## Layout

- A 248px green rail beside a working column of at most 68rem with 2.75rem top padding and 2.5rem between sections.
- Below 860px the rail becomes a top band: lattice strip, mark, a horizontally scrolling stage row, then the user line. Tables marked `stack` turn into one block per row with the key on the left.
- Nothing scrolls sideways at 390px; wide tables scroll inside `.table-wrap`.

## Elevation & Depth

Flat. No shadows. Hierarchy comes from 2px ink rules, the green rail and tint bands.

## Shapes

Square corners only (`rounded.none`). The square is the brand's unit: stage numerals, state markers, count chips, the Gitterwerk mark.

## Components

### Buttons
- 2px ink outline, Josefin label type, 44px tall; hover fills ink with paper text. **Primary**: green fill, paper text, hover green-deep. One primary per screen region at most (the "Fix factory/" action).

### Navigation
- The rail lists "Needs you", then the stages I Refine, II Plan, III Morning report, IV Review, each with a numeral square and a count chip (paper on green; dimmed when zero), then a mist rule and the utilities Health & settings and Audit log with dotted squares. The active item gets green-deep ground and a filled paper numeral.

### Inbox (signature)
- An ordered list between a 2px ink rule above and below; rows separated by hairlines. Each row: stage numeral square, subject in Josefin with a stone detail line, and the action button on the right (below the text on phones). The configuration row comes first on a critical band.

### Tables
- Header in label type between a 2px ink rule and a 1px ink rule; rows with hairlines; a closing 2px rule. Keys in Josefin bold; numbers tabular and right-aligned. Key-value tables (`keyed`) put the label in a bold row header.

### State markers and notices
- `.state`: a 0.65rem square outline plus the state's name; filled for done, critical for problems. `.notice`: tint band with a green square, for "Not built yet" and similar information.

### Lattice band
- The brand's Gitterwerk lattice (24px cells, 3px mist lines on green, 2 rows; 16px cells on phones) across the top of the rail. Decoration stays there; it never enters the working column.

## Do's and Don'ts

### Do:
- Do open and close lists and tables with 2px ink rules.
- Do name every state in words next to its square.
- Do use the roman numerals only for the four stages, in workflow order.

### Don't:
- Don't add rounded corners, shadows or gradients.
- Don't use glyphs or emoji as icons; draw squares or SVG.
- Don't spread green fields into the working column beyond buttons and markers.
