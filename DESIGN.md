---
name: Software Factory
description: A calm, light operator UI in Künstl green; every page answers what is waiting and what to do next.
colors:
  green: "#1f4d3a"
  green-deep: "#163a2b"
  accent-soft: "#e6f0ea"
  focus: "#2f7a58"
  canvas: "#fbfcfb"
  sidebar: "#f3f6f4"
  surface: "#ffffff"
  surface-hover: "#f6f8f7"
  border: "#e1e6e3"
  border-strong: "#c8d0cc"
  text: "#121a16"
  muted: "#5a6560"
  faint: "#66706b"
  critical: "#b42318"
  critical-soft: "#fdf1ef"
  critical-border: "#f4c7c1"
  dark-canvas: "#0d110f"
  dark-sidebar: "#111613"
  dark-surface: "#151b18"
  dark-surface-hover: "#1b2420"
  dark-border: "#252e2a"
  dark-border-strong: "#35403b"
  dark-text: "#e6ebe8"
  dark-muted: "#9da8a2"
  dark-faint: "#7f8a84"
  dark-accent: "#2f7a58"
  dark-accent-hover: "#38916a"
  dark-accent-soft: "#17291f"
  dark-accent-text: "#8fd0ae"
  dark-critical: "#ff9b91"
  dark-critical-soft: "#2b1614"
  dark-critical-border: "#5c2a25"
typography:
  headline:
    fontFamily: "Geist, Segoe UI, system-ui, sans-serif"
    fontSize: "1.75rem"
    fontWeight: 600
    lineHeight: 1.2
    letterSpacing: "-0.025em"
  title:
    fontFamily: "Geist, Segoe UI, system-ui, sans-serif"
    fontSize: "1.25rem"
    fontWeight: 600
    lineHeight: 1.2
    letterSpacing: "-0.015em"
  body:
    fontFamily: "Geist, Segoe UI, system-ui, sans-serif"
    fontSize: "1rem"
    fontWeight: 400
    lineHeight: 1.5
    fontFeature: "\"ss01\", \"cv11\""
  label:
    fontFamily: "Geist, Segoe UI, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 500
    lineHeight: 1.2
  caption:
    fontFamily: "Geist, Segoe UI, system-ui, sans-serif"
    fontSize: "0.8125rem"
    fontWeight: 500
    lineHeight: 1.2
  mono:
    fontFamily: "Geist Mono, ui-monospace, Cascadia Mono, Consolas, monospace"
    fontSize: "1rem"
    fontWeight: 500
    lineHeight: 1.5
rounded:
  sm: "6px"
  md: "8px"
  lg: "12px"
  pill: "999px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "12px"
  lg: "16px"
  section: "32px"
  page-top: "20px"
components:
  button:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    typography: "{typography.label}"
    rounded: "{rounded.md}"
    padding: "7px 12px 7px 14px"
    height: "36px"
  button-hover:
    backgroundColor: "{colors.surface-hover}"
  button-primary:
    backgroundColor: "{colors.green}"
    textColor: "{colors.surface}"
    typography: "{typography.label}"
    rounded: "{rounded.md}"
    padding: "7px 12px 7px 14px"
    height: "36px"
  button-primary-hover:
    backgroundColor: "{colors.green-deep}"
  button-row-action:
    backgroundColor: "{colors.accent-soft}"
    textColor: "{colors.green}"
    typography: "{typography.label}"
    rounded: "{rounded.md}"
    padding: "7px 12px 7px 14px"
    height: "36px"
  button-row-action-hover:
    backgroundColor: "{colors.green}"
    textColor: "{colors.surface}"
  nav-item:
    textColor: "{colors.muted}"
    typography: "{typography.body}"
    rounded: "{rounded.md}"
    padding: "6px 10px"
    height: "38px"
  nav-item-active:
    backgroundColor: "{colors.accent-soft}"
    textColor: "{colors.green}"
  stage-chip:
    backgroundColor: "{colors.accent-soft}"
    textColor: "{colors.green}"
    rounded: "{rounded.sm}"
    size: "28px"
  stage-chip-current:
    backgroundColor: "{colors.green}"
    textColor: "{colors.surface}"
  count:
    textColor: "{colors.text}"
    typography: "{typography.caption}"
    rounded: "{rounded.pill}"
    padding: "1px 7px"
  tally:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.muted}"
    typography: "{typography.label}"
    rounded: "{rounded.pill}"
    padding: "2px 10px"
  panel:
    backgroundColor: "{colors.surface}"
    rounded: "{rounded.lg}"
  table-head:
    backgroundColor: "{colors.surface-hover}"
    textColor: "{colors.muted}"
    typography: "{typography.label}"
    padding: "10px 16px"
  problems:
    backgroundColor: "{colors.critical-soft}"
    textColor: "{colors.critical}"
    rounded: "{rounded.lg}"
    padding: "10px 16px"
---

# Design System: Software Factory

## Overview

**Creative North Star: "The Night-Shift Handover Sheet"**

The operator UI reads like the sheet one shift leaves for the next: how much is waiting, in which stage, and the one thing to do about each item. A near-white canvas carries a pale grey-green sidebar and white panels drawn with 1px hairlines and gently rounded corners. Hierarchy comes from size and weight in one sans family (Geist) on a strict five-step scale, with Geist Mono reserved for the things a developer copies: ticket keys, commits, paths, actions and times. Lucide line icons, drawn at stroke 2, are the only pictorial vocabulary.

Density is balanced, the way everyday developer tools are: rows are about 64px tall in the inbox and about 50px in tables, the body never drops below 16px (the projector floor from PRODUCT.md), and there is one working column next to the sidebar. Green is rare on purpose. It marks only what you act on, where you are, and what is done; everything else is grey-green neutral. The brand anchor is the Künstl green (#1f4d3a) and the factory mark, a white factory with a sawtooth roof, a chimney and a row of windows on a green rounded tile (ADR-0041). The same drawing is the favicon and the desktop app icon.

This system replaces the earlier print-style Künstl look. Confirmed rejections (PRODUCT.md, ADR-0011): Josefin Sans, square-only corners, lattice bands, 2px ink rules, tracked uppercase labels, outlined boxes everywhere.

**Key Characteristics:**
- Light canvas, pale sidebar layer, white hairline panels; full dark theme mirrors every role.
- One sans at 13/14/16/20/28, sentence case throughout, no tracked caps.
- Mono only for copyable identifiers and times.
- Green carries three meanings only: action, current location, done.
- Stages numbered I-IV in workflow order, drawn the same way in nav and inbox.
- State is always a dot plus a word, never colour alone.

## Colors

A grey-green neutral family with a single deep green accent and a single red for problems; the dark theme swaps every role, not just the canvas.

### Primary
- **Künstl Green** (green): the brand accent. Fills primary buttons, the current page's stage chip, a non-zero count on the active nav item, the factory mark's tile and the Demo mode label. In light mode it is also the accent text colour (links, active nav label, filled states, row-action labels).
- **Deep Künstl Green** (green-deep): hover for filled green controls only.
- **Green Wash** (accent-soft): the soft fill behind the active nav item, inbox stage chips, row-action buttons, the Demo mode pill and text selection.
- **Signal Green** (focus): the 2px focus outline. In the dark theme this role becomes the pale mint (dark-accent-text), and the filled accent lightens to dark-accent so it holds contrast on near-black.

### Neutral
- **Paper Canvas** (canvas): the page background behind the working column.
- **Sidebar Mist** (sidebar): the one tinted layer, the sidebar (and the top bar on narrow screens), and the fill of the floating bars at the bottom of the window.
- **Panel White** (surface): panels, the tally pill, default buttons.
- **Row Hover** (surface-hover): row hover, table header band, default button hover.
- **Hairline** (border): every 1px divider and panel edge.
- **Strong Hairline** (border-strong): default button outline, hollow stage chips in the nav, scrollbars.
- **Ink** (text): headings, body, counts.
- **Slate** (muted): leads, detail text, inactive nav labels, table headers.
- **Faint Slate** (faint): nav group labels, nav icons, zero counts, hollow state dots.

### Critical
- **Problem Red** (critical), **Problem Wash** (critical-soft), **Problem Edge** (critical-border): configuration errors and what stops the night only: the problems list, a configuration or token row in the inbox, the bad state dot (a failed connectivity check, a token that expires within 14 days, has expired or is not stored, REQ-008) and a refusal the UI shows; the destructive button of a dialog that deletes work (ADR-gzq6).

### Named Rules
**The Three Greens Rule.** Green means exactly one of: something you can act on, where you are, or something that is done. A count, a heading, a chart or a decoration is never green. Counts stay neutral and turn green only on the active nav item.

**The Both Themes Rule.** Every colour is a role token with a light and a dark value; components reference roles, never hex. A new colour lands in both `:root` and both dark blocks or it does not land.

The theme follows the operating system unless the user picks Light or Dark with the theme button in the sidebar's footer (REQ-020 AC9): a quiet icon button in `--faint` (monitor, sun or moon for System, Light, Dark), no border or fill until hover, and each press goes to the next theme. A pick sets `data-theme` on `<html>`, applied before the first paint.

## Typography

**Display Font:** none; the largest step is the page headline.
**Body Font:** Geist (with Segoe UI, system-ui), self-hosted variable font, stylistic sets ss01 and cv11 on.
**Label/Mono Font:** Geist Mono (with ui-monospace, Cascadia Mono, Consolas).

**Character:** One neutral, modern grotesque does all the work through size and weight; its mono sibling marks what is machine-identified, so a key reads as a key at a glance.

### Hierarchy
- **Headline** (600, 28px, 1.2, -0.025em): the page h1, one per page, followed by a tally pill.
- **Title** (600, 20px, 1.2, -0.015em): section h2 such as Tickets, also with a tally pill.
- **Body** (400, 16px, 1.5): leads (max 48rem), table cells, inbox details, nav labels (500). h3 sits here at 600.
- **Label** (500, 14px): buttons, table headers, tally pills, the sidebar foot, stacked-table labels.
- **Caption** (500-600, 13px): counts, nav group labels, the Demo mode pill, numerals in nav stage chips. Never body copy.
- **Mono** (500, 16px): ticket keys, commits, paths, actions, times; `code` inline runs at 0.875em.

### Named Rules
**The Sentence Case Rule.** Every label, header and button is in sentence case at normal tracking. Hierarchy is size and weight, never uppercase or letter-spacing.

**The Mono Means Machine Rule.** Geist Mono is used only for identifiers and timestamps a developer might copy or compare. Prose, names and labels stay in Geist.

**The Projector Floor Rule.** Reading text is 16px. 13px and 14px exist only for chrome (counts, labels, buttons, headers), never for content a participant must read.

## Layout

A two-column shell: a sticky 15rem sidebar (brand, Needs you, a "Workflow" group with the four stages, a "Factory" group with Metrics, Health & settings, Audit log and Getting started, then a foot with the Demo mode card and one line with the signed-in user and the live state) beside one working column capped at 72rem (the review board and the audit log take the full width, ADR-28zk, ADR-p4fh). The column pads 20px at the top (`--page-top`, ADR-64v9), clamp(16px, 4vw, 48px) at the sides and 64px at the bottom, and stacks its blocks 32px apart; within a section, heading and panel sit 14px apart. Every page opens with the same head: headline (plus tally) and a one-line lead.

Spacing runs on a 4px base, mostly 8 / 12 / 16 with 32 between sections. Rows in panels pad 14px vertically and 16-18px horizontally; table cells pad 12px by 16px with 18px at the outer edges so content lines up with the inbox. Cells are top-aligned so wrapped text reads from the first line; a button in a cell overhangs the cell padding by 6px above and below, so it centres on that first line and does not make the row taller.

In the desktop app the window has no system title bar (REQ-017 AC10): a 36px bar above the shell continues the sidebar's tint and the canvas to the window's top edge, with no title and three 46px-wide icon buttons at the right (Lucide minus, square or copy for Restore, x; 16px, stroke 1.5, Slate, Row Hover on hover). Close turns #c42b1c with a white x on hover, as Windows does. The bar drags the window. Under it the column scrolls on its own, not the window, so the scrollbar starts below the bar and never runs beside or over Close. Under it the column pads 8px at the top and the sidebar 4px, so the brand starts just under the bar, level with the breadcrumb (ADR-64v9); at 860px and below the top bar pads 4px. In a browser there is no bar.

At 860px and below the sidebar becomes a sticky top bar: brand and the Demo card, folded into a pill ("Demo mode" and, in the desktop app, "Switch to real mode →"), on one line, the nav as a horizontally scrolling row of 40px pills that fades out at the right edge, group labels, the card's note, user name and live state hidden. The column pads 16px top and 16px sides (respecting safe-area insets) and stacks 24px apart. Inbox rows put the action under the text; tables marked as stacking become one block per row, key on the left and labelled values beneath.

## Elevation & Depth

Nearly flat. There is one raised layer: panels on the canvas. Depth is carried by the tinted sidebar, the white surface and its 1px hairline; the shadow under a panel is a barely-there 1px ambient that disappears entirely in the dark theme. A stronger lifted shadow exists only for dialogs and for the bars that float at the bottom of the window.

### Shadow Vocabulary
- **Rest** (`box-shadow: 0 1px 2px rgba(18, 26, 22, 0.05)`; dark: none): panels, inbox, table wrapper and default buttons.
- **Raised** (`box-shadow: 0 1px 2px rgba(18, 26, 22, 0.06), 0 4px 12px -4px rgba(18, 26, 22, 0.08)`; dark: `0 4px 16px -4px rgba(0, 0, 0, 0.5)`): modal dialogs, and the bars that float over the page (the approval bars, the review page's post bar; ADR-b25v).
- **Floating bar** (ADR-b25v): a bar sticky at the bottom of the window stands apart from the white panels scrolling under it. Its fill is Sidebar Mist with a Strong Hairline, 12px corners and the raised shadow, over a canvas fade that starts 24px above it and runs down to the window's edge, as under the answer box. Quiet buttons keep their Panel White fill on the tint.

### Named Rules
**The One Raised Layer Rule.** Panels sit on the canvas and rows sit inside panels, separated by hairlines. Never nest a panel in a panel, never add a card inside a row.

## Shapes

Gently rounded, never pill-shaped containers. Three radii plus a pill: 6px for small marks (stage chips, the focus outline), 8px for controls (buttons, nav items), 12px for every panel (inbox, table wrapper, notice, empty state, problems list, dialog). Pills (999px) are reserved for counts, tallies and the folded Demo card on narrow screens. Dots are circles: 10px state dots, and nothing else carries a dot. Borders are always 1px hairlines; the only 2px line is the focus outline. A hollow state dot is a 1.5px ring drawn as a border inside its fixed 10px box (an inset shadow blurs at that size), so hollow and filled dots have the same diameter; other hollow marks (stage chips in the nav) use an inset 1-1.5px ring so they do not shift layout.

## Components

### Buttons
Quiet, compact, directional: every button ends in a small chevron that nudges 2px right on hover, saying "this takes you there".
- **Shape:** gently rounded (8px), min height 36px (40px on touch layouts).
- **Default:** Panel White fill, Strong Hairline border, Ink label at 14px/500, rest shadow.
- **Primary:** filled Künstl Green with white label; hover to Deep Künstl Green. Used for the one most consequential action (for example a configuration fix).
- **Destructive:** Panel White fill, Problem Edge border, Problem Red label, Problem Wash on hover, no chevron. Only as the action of a dialog that deletes work (Discard, ADR-gzq6), never on the page itself.
- **Row action:** inside the Needs-you list, buttons take the Green Wash fill with a 30% green border and green label, no shadow; on hover they fill solid green with white text.
- **Hover / Focus / Active:** 150ms ease-out colour transitions; 2px Signal Green outline at 2px offset; 1px press-down on active. Disabled is 50% opacity.

### Chips
- **Stage chip:** a 28px rounded square (6px) holding the stage numeral I-IV (or "!" for configuration). In the inbox it heads each stage group in Green Wash with green numeral; for the configuration group it fills Problem Red. In the nav it shrinks to 22px, goes hollow (Strong Hairline ring, Slate numeral) and fills solid green on the current page.
- **Count:** a 13px tabular-figure pill on a 9% ink tint; zero counts drop the fill and turn Faint Slate. Green only on the active nav item.
- **Tally:** a 14px Slate pill with a hairline border on white, beside headlines and section titles ("4 open", "4 tickets").
- **Demo card:** in the sidebar foot, one Green Wash block (8px radius): "Demo mode" in green 14px/600, a Slate 13px note ("Fake tracker, repo and CI"), and in the desktop app "Switch to real mode →" as a green 14px/600 text button at least 28px tall, no underline. No dot: a dot means a state (the live stream), never the mode. Below it, one Slate line: the user name in Ink 600 at the left, the live state dot and word at the right.

### Cards / Containers
- **Corner Style:** 12px.
- **Background:** Panel White; problems use Problem Wash with Problem Edge.
- **Shadow Strategy:** rest shadow only (see Elevation & Depth).
- **Border:** 1px Hairline.
- **Internal Padding:** rows 14px by 16-18px; notices and empty states 14-16px by 16-18px with a leading 18px icon.
- **Notice:** a Lucide info icon in green plus Slate text with a bold Ink lead-in ("Not built yet: ..."), used for features planned for a later milestone.
- **Empty state:** a green check icon and one plain sentence ("Nothing needs you right now.").

### Disclosure
Every part that folds is a native `<details>`; its summary starts with a 16px Lucide chevron-right in Slate that turns down (90°, 150ms ease-out, none with reduced motion) when open. The browser's triangle never shows. A summary that is a list or panel row is at least 40px tall with Row Hover on hover. A panel that folds ("Research findings", "Hidden scenarios") makes its summary the panel's full-width head at 600 with a Hairline under it when open. A compact summary with a Slate text toggle ("Details", "Files", "Show checks") puts the chevron after the word, never underlined.

### Navigation
- **Style:** vertical list in the sidebar, items 38px tall, 8px radius, 16px/500 Slate labels with an 18px Lucide icon or a stage chip, count pill at the right.
- **Hover:** a 5% ink tint and Ink label.
- **Active:** Green Wash fill, green label at 600, green icon, filled stage chip, green count.
- **Groups:** 13px/500 Faint Slate labels in sentence case ("Workflow", "Factory").
- **Mobile:** a horizontally scrolling row of 40px items under the brand, group labels hidden.

### Breadcrumb
A page below a list page (a ticket's refinement, a new feature, a plan, a run) opens with a breadcrumb above its title (REQ-020 AC8): the list's name as the navigation names it, as a link in Accent Text without an underline until hover, a Faint Slate "›", then the page itself in Slate ("Plan › ACME-101"), all 14px/500. It is the way back; the sidebar's active item still marks the section. In the refinement chat it sits in the sticky head, which never moves while the chat scrolls.

### Tables
Plain data in a panel. Header band in Row Hover at 14px/500 Slate; cells 16px with 1px hairline row dividers; tabular figures; numbers right-aligned. Keys and times in mono. Rows tint on hover except in key-value tables, whose row headers are 12rem Slate labels. The audit log (ADR-p4fh) has a fixed layout: When 11.5rem, Who 10rem, Action and target 18.5rem (the mono action on one line, the target beneath it in 14px Slate), Details the rest; every cell wraps anywhere, rows pad 8px vertically, and below 860px each entry stacks in one column with the time on top.

### State Indicator (signature)
A dot and its word, always together. Hollow Faint Slate ring = not yet; filled green dot with green 500 label = done; filled red dot with red 500 label = problem; in a step row the current step is an Accent Text ring around a small Accent Text centre, its word in Ink 600. The dot never shrinks and sits centred on the first line of a word that wraps.

### Diff lines
The review board's diff view (REQ-026, ADR-0026) is the one place where colour tints content. Added lines take a pale green (`--diff-added`), removed lines a pale red (`--diff-removed`); the words that changed within a replaced line take the stronger `--diff-added-word` / `--diff-removed-word`. Every line keeps its `+` or `-` marker, so colour is never the only signal; lines carry no line numbers (ADR-pr4m). Code is Geist Mono at 14px; unified lines scroll sideways, side-by-side lines wrap. Syntax colours are muted role tokens (`--syntax-keyword` violet, `--syntax-type`, `--syntax-number` and `--syntax-tag` blue, `--syntax-string` rust, `--syntax-comment` grey and italic, `--syntax-key` violet), never the brand green, each at least 4.5:1 on every line background in both themes. A kept finding sits below its line as an ordinary finding row; a decided one shows its state word ("Will be posted" filled, "Dismissed" hollow) beside its buttons. The current hunk on the keyboard gets the 2px focus ring. On narrow screens unified lines wrap too.

Outside the diff view the same `--syntax-keyword` violet marks the clause words of Given/When/Then examples and EARS rules (When, While, If … then, Where, shall; REQ-038) in the refinement chat, the draft's rules and the Plan page's rules, at weight 500, so the structure of a rule reads at a glance; feature files in the draft use the code block of the review board. The words stay text, and the weight keeps them apart from the prose without colour alone.

### Form controls

Choices are never bare browser controls. A single choice among a few short answers (a grilling round's answers) is a numbered column of **option rows**, as in a terminal (ADR-0074): 40px tall, at most 30rem wide, 8px corners, a Strong Hairline border on Panel White, body text at 400, a 24px key square (Row Hover, Slate numeral at 600) at the left. The chosen one turns Green Wash with a Künstl Green border and Accent Text, its key square fills Künstl Green, and a 16px Lucide check (not the circled one) sits at the right edge; a quieter option (Leave open) reads in Slate. The keys 1 to 3 pick an answer. A real radio sits under each button, invisible but focusable, and the focus outline is drawn around the whole button. Option buttons never carry a dot: dots are state dots only. A **checkbox** is a 16px box with 4px corners and a 1px Faint Slate ring (3:1 or more on Panel White and the canvas); ticked, it fills Künstl Green with a white Lucide check. Its label sits beside it at 8px (6px in dense rows), and the whole label is the target. Disabled controls fade to half opacity and do not react to hover.

### Plan tasks
The Plan page (REQ-034) shows a task as text, not as a form. The first line holds the task number in Slate, the title at 600, then at the right edge the size as a small hollow label (`S`, `M`, `L`; `L` in Problem Red, the size that fails check 3) and the risk tier as a word ("Low risk" in Slate, "Medium risk" in Ink, "High risk" in Problem Red with the Lucide alert icon). There is no state dot. Below it, a small two-column list: the test or check, the covered rules as Green Wash chips ("Rule 1", with the rule's text as the tooltip; only the covered rules, never every rule), and the files as a mono list, one per line. Anything missing ("No test or check", "No rule", "No file") reads in Problem Red. On a draft, quiet Edit and Remove buttons follow, plus Split on a task of size `L`. Edit opens one task at a time as a compact form on a Surface Hover tint: title and size on one line, then check, files, and the rules as a single row of checkboxes. "Done" closes it. A check that names a test (`ThermostatTests: EffectiveTarget_WhenAtNight_ShouldBeThreeDegreesLower (23:00 and 05:59)`) reads as a sentence in Ink ("Effective target when at night should be three degrees lower"), its inputs as small hollow mono values beside it, and the full test name below in 12px mono Slate, breaking at its dots and underscores; any other check stays text. A Risk row names, in Slate, the reason of the zone that set the tier and the mono file name ("Production code · Thermostat.cs"). The research findings, the risk, rollback and out-of-scope texts are the agent's Markdown, rendered as lists, inline code and highlighted code blocks, never shown as raw markup. Risk stands in a notice under "Risk and scope", headed by the plan's highest tier as the same word; only High tints it Problem Red Wash, Medium takes a Strong Hairline, Low a plain hairline. Rollback, out of scope and open questions follow as a two-column list; one Edit button opens all four. The page reads in the order of the review: spec, research findings (open), tasks, risk and scope, then the five checks and the run. When all five are met, the checks fold into one panel row: the summary chevron and "5 of 5 checks met" as a filled state indicator; while one is not met the row is open and the indicator hollow red (ADR-b25v). On an approved plan the Run panel ends with the sub-tasks approval wrote: a 16px/600 heading ("Sub-tasks in Jira") and one hairline row each, the mono key before the title; or one Slate line saying why there are none. The Run panel names the run type in one line (the description at 600, the mono name and the issue type in Slate) with a quiet Change at its right edge that opens the run-type list and a Done that closes it. At the end of a draft plan sits the approval bar of the refinement page, sticky 12px above the bottom of the window: "Ready to approve: 5 of 5 checks met" in Accent Text at 500 (Slate with the first check not met, or "Unsaved changes: save the draft to check them"), what approval starts in 13px Slate below it ("Starts implement-ticket · 2 tasks · Medium risk") and, on a line of its own, what it writes to the tracker first ("Creates 2 sub-tasks in Jira, one per task", or "No sub-tasks: …" with the reason; REQ-034 AC16), then Approve and start, Save draft, Write plan again and the unsaved-changes note; a refused write takes a full row. While there are unsaved changes Save draft is the primary button and Approve and start is quiet; otherwise Approve and start is primary. While a bar is shown the page keeps 7rem of scroll padding at the bottom, so a focused field never hides behind it. Each check is one hairline row with a single marker: its number in Slate, the check in Ink, and the state indicator ("Met", "Not met") at the right edge; the number never shares the row with a leading dot. Only the clicked button says what runs ("Saving…", "Splitting…", "Starting…"); the others fade, words unchanged, and a Slate "Unsaved changes" or "No unsaved changes" sits beside them.

While a plan is written, a panel with a Strong Hairline replaces the Write plan panel (or sits above the faded, inert draft when it is written again): a small green ring spinner, the heading, the elapsed time as a tally on the right, the current step as a sentence in a status region ("Step 1 of 2: Researching the code…"), both steps as state indicators, and a quiet Cancel. The keyboard moves to the panel when writing starts. With reduced motion the spinner stands still.

### Review board
Hunks are plain panels with 1px hairlines; no coloured edge stripe. A hunk's tier is a sentence-case word at 14px/600: "High" in Problem Red with the 10px red dot, "Medium" in Ink, "Low" in Slate. Signals follow the tier sentence as Slate text separated by middle dots, never pills. The board takes the full width of the column (ADR-28zk): a sticky rail on the left (clamp(15rem, 18vw, 20rem); stacked above the review at 1100px and below) holds two panels, each headed by a 14px/600 title. "Pull requests" has one hairline row per open pull request, one pull request shown at a time (ADR-0047): mono `#id`, title, then Slate open findings and files viewed; the runs of one ticket sit indented under a row with the mono ticket key, and the chosen row takes Green Wash with a green `#id`. "Files" is the shown pull request's tree: one folding row per folder (a `<details>` with the chevron, mono 12px Slate) with its files indented under it, each file row 32px tall with a state dot (hollow: not viewed, filled green: viewed; the word is in the row's accessible name), the mono file name at 500 (Slate once viewed), the tier as a 12px word and the open findings as a count; the current file takes Green Wash. A pull request's hunks sit in one panel per file in the tree's order: the file head carries the tier, the mono path and a "Viewed" checkbox in an 8px bordered label at the right edge (Green Wash with a green border when ticked), and its hunks follow divided by hairlines; a viewed file folds to its head. The diff layout is one quiet toggle button with the Lucide columns-2 icon, "Side by side", which takes the chosen look (Green Wash, green border) while pressed. A finding is a callout inside the diff, on a Row Hover strip: a 12px-radius panel with a Strong Hairline and the panel shadow, its severity as a state indicator (filled red for Critical and Major, hollow for Minor and Info) followed by the Slate category, the reason in Ink below, and at the right its state as a state indicator ("Open" hollow, "Will be posted" and "Posted" filled green, "Dismissed" hollow) before Accept and Dismiss. An open Critical or Major finding takes Problem Wash and Problem Edge, an accepted or posted one Green Wash with a green border, a dismissed one Row Hover with its text faded; the keyboard's current finding has the focus outline. A hunk repeated from a run listed above folds to its head with "Same as in #n". Posting sits below a pull request's hunks: a hairline panel with a Slate status line, which turns into a sticky bar with the primary "Post …" button once a finding is accepted.

### Refinement chat
The refinement chat (REQ-002 AC13-AC15) is a conversation, not a table. Agent turns are body text beside a 24px factory mark, with no box; the user's turns sit right-aligned in a neutral box (Row Hover fill, Hairline border, 12px, at most 36rem or 85% wide). Author names are for screen readers only, and the thread is a `role="log"`. The answer box is one 12px field with an icon-only send button (Künstl Green, Lucide arrow-up) inside it, pinned to the bottom of the window over a short canvas fade. While the agent asks, the page fills the window: the column scrolls on its own beside the sidebar, the head (title, lead, step row) sticks to its top over the same fade, and the answer box sits at the bottom even when the conversation is one turn long. It grows with its text, and Enter sends. Above it sits the rule the answer is for. The agent never fills the answer box (REQ-002 AC7): its proposal stands in its newest turn, below its words (ADR-0074), under a 13px Slate heading at 600 ("Suggested answer", "Proposed rules", "Proposed examples") in a Panel White card with a Hairline border and 12px corners, one row per line with a Hairline between rows and a rule's name at 600 on its own line above its sentence, no coloured edge (ADR-0077), with a separate primary button below it: "Accept" for an answer, beside a quiet "Edit in answer box" that fills the box only while it is empty; "Accept rules" or "Accept examples" for the rules and examples (AC23), with a Slate "or say below what to change, in your own words" beside it. Then the answer box is labelled "What should change?"; earlier proposals stay in their turns in the same card, without buttons; an accepted one wears a 24px Künstl Green circle with a white Lucide thumbs-up on its bottom right edge instead of a "Looks right." turn (ADR-0077). The answer box has no visible label (it is for screen readers); while the conversation is scrolled up from its end, a 32px round Panel White button with a Lucide arrow-down sits centred on the box's top edge and goes back to the end. A quiet icon-only paperclip sits inside the answer box at its left edge. Attached files sit inside the box above the text as chips (REQ-037 AC1): 32px, 8px corners, Row Hover fill with a Hairline border, a small Slate paperclip, the name in mono (cut with an ellipsis), the size in Slate and an icon-only x; a Künstl Green line under the box says they join the context when sent. While the answer names an issue, a Künstl Green line under the box says which issues it will look up when sent. The column is up to 56rem wide, on a page of up to 84rem (ADR-0077). Start over and Discard sit as quiet buttons at the right end of the step row, and each asks in a dialog first (the raised shadow). Once Start over is confirmed, the conversation and the draft leave the page at once: under the step row stand "Starting over" at 600, a Slate line saying what is cleared and that the context stays, and the agent's activity line as in a pending turn, which takes the focus, until the first question arrives (REQ-002 AC32). The Discard dialog names what is deleted and that nothing is written to the tracker; its action is the destructive button, and a refusal stands in the dialog in Problem Red (AC34). A grilling round (REQ-002 AC16) replaces the answer box with "Your answers": a row of tabs over a Hairline rule, one per question with its title at 14px/500 in Slate (the shown one in Ink at 600 over a 2px Accent Text underline), and no mark for its state: whether a question is answered, left open or still without an answer is in the tab's accessible name only, since a square before a title reads as a checkbox (ADR-t6ss). Below sits one question at a time: the question in Ink (its count and title for screen readers only, since the tab shows them), and the option rows, up to 40rem wide: the recommendation itself under a 13px Accent Text "Recommended" label at 600 in a row with a Künstl Green border (the row grows with the text), Something else…, Leave open in Slate (ADR-0077), with nothing chosen until the developer picks (ADR-t6ss); after the last pick the focus moves to Send answers; Something else opens a field below, and the other choices move on to the next question without an answer. The primary "Send answers" waits until every question has a choice; the quiet "Move on" carries a Slate line saying what it costs. The round is not pinned to the bottom, and its turn in the thread shows only its first line, also once sent; the sent answer lists each question as its title at 500 beside a 13px Slate "Recommended" or "Your answer" at 600, and below it the decision in Ink (the recommendation's text or the developer's words), or "Left open" in Slate, never "1. yes" (ADR-0077). The draft stacks, under the Definition of Ready, a new feature's Name, Open questions, Rules and scenarios, Today's code, Decisions (question in Slate, answer in Ink) and Hidden scenarios; it lists no sub-tasks, since each repeats its rule (REQ-002 AC9). Once the agent stops asking (REQ-002 AC30, ADR-0083), the conversation folds into one panel row under the step row: the summary chevron of every fold, "Conversation" at 500 and its number of turns in a tally; opened, the thread sits inside the panel below a Hairline. The draft follows it. The step row ends with a fifth step, "Approve", current while the draft waits and filled once approved, and the agent's last turn ends with an Accent Text link at 500, "Go to draft" with a Lucide arrow-down, to the draft below the opened conversation (REQ-002 AC31). At the end of a draft that is not approved sits the approval bar, the same floating bar as the review page's post bar, sticky 12px above the bottom of the window: the Definition of Ready as one line at 500 (Accent Text "Ready to approve: 6 of 6 checks met", or Slate with the first check not met), what approval writes in 13px Slate below it ("Writes the spec as a comment in Jira; sub-tasks follow when the plan is approved", ADR-d6mj), then the primary Approve, Save draft and Send back; the approval's progress and a refused write take a full row in it. While a check against today's code runs (REQ-002 AC35, ADR-mj3n), that row holds the small green ring spinner, its step as a sentence at 500 ("Step 2 of 2: Running the hidden scenarios on 0123456789…") with who started it in Slate at 400 ("· started by the factory"), the elapsed time as a tally and a quiet Cancel at the right end; the line above says "Checking against today's code…", the check button leaves the bar, Approve waits, and Save draft and Send back stay usable. A check that stopped says why in Problem Red ("The last check stopped: …") in the bar and in Today's code, and the button reads "Check again". Beside the conversation, in a column of 17rem to 22rem on the right that stays in view (above it below 1100px), "Agreed" lists what was accepted (Idea, Why, and while the agent asks, Rules with their count) as one panel of hairline rows whose Accent Text labels open to show the text at 14px (ADR-0074). Below it "In the code today" (ADR-0073, ADR-0077) is one panel of two hairline rows that fold, "To change" open and "Already there" folded, each with its count in a small tally, and a one-line Slate note on when the code was read. Below it a "Context" section (REQ-037 AC13) lists the files and issues the agent reads, one hairline row each in one panel at 14px: the kind ("File", "Jira", "GitHub") in Slate before the reference in mono, an issue's summary and the size in Slate beneath, and an icon-only Lucide x to remove it at the right edge. Below the list a Slate line says how files come in (the paperclip in the answer box, or a drop) and that issues named in the chat are added. The column has no button or field to add context (AC12, ADR-0074). While files are dragged over the page, the working column shows a 2px dashed Künstl Green frame over a Green Wash with "Drop to attach to your answer", or "Drop to add to the context" where there is no answer box. A new feature's page is the same page under the headline "New feature", with no start form (ADR-0058): it opens with one agent turn asking what the developer has in mind and the answer box, and the first message starts the refinement. Its lead is the feature's name, or "Named once the idea is agreed" in Slate until the agent names it; the draft has a "Name" field above the spec.

### Getting started
The page after the setup (REQ-036). The mode is one Slate line under the "Setup" title, not a notice. The setup checks sit in one panel, one hairline row per check: the check's name at 600 in a 12rem column, its Slate detail (commits and times in mono) and, when it is not done, a fix line in Ink below it, then the state indicator ("Done", "Not yet", "Problem") at the right edge. A row with a problem takes Problem Wash and red detail, like a configuration row in the inbox. When every check is done, the panel folds to one line ("Done · The setup works") with a "Show checks" toggle. The four stages reuse the Needs-you inbox rows with a bold stage name in a 9rem column instead of a mono key. The current stage has a filled chip and the page's one primary button. Later stages have a hollow chip, a Slate name, no button and a Faint Slate "Opens when …" line. "Go to Needs you" is a default button at the end. On the overview a notice with the Lucide flag points to the page until the person hides it; "Hide" is a quiet text button at the notice's right edge, 40px tall on touch layouts.

### Needs-You Inbox (signature)
One panel, grouped by stage (REQ-016 AC8): a group per stage with items, configuration and tokens first as "Factory". Each group opens with a header line (14px, 600, Ink): the stage chip, the stage name and a count pill; a hairline separates the groups. Its rows carry no chip: each is a two-column grid, mono key with the Slate summary, then exactly one row action locked to the right edge, indented so the key lines up with the stage name. The key column is as wide as the longest key on the page (7 to 20 characters of the mono font, `--key`), and a key never wraps, so every summary starts at the same place. A folded row (several tickets without a refinement, "Choose one") names its count in sans 600 instead of a mono key. Rows divide with hairlines and tint on hover; a configuration row takes Problem Wash and red detail text, its group's chip fills Problem Red, and its action is primary. The getting-started page keeps the ungrouped three-column row with a chip per row.

## Do's and Don'ts

### Do:
- **Do** reference role tokens (`--accent`, `--surface`, `--border`, `--muted`) so both themes follow automatically.
- **Do** give every inbox row exactly one action, in sentence case, at the right edge.
- **Do** draw stages as numerals I-IV in workflow order with the same chip in nav and content.
- **Do** pair every state colour with a dot and a word.
- **Do** keep reading text at 16px and use the 13/14/16/20/28 steps only.
- **Do** add icons by copying Lucide SVG paths into the Icon component; stroke 2, 18px, currentColor.
- **Do** keep the existing class names (`shell`, `sidebar`, `nav`, `inbox`, `stage`, `count`, `tally`, `table`, `state`, `notice`, `empty`, `problems`, `button`); pages and tests read them.

### Don't:
- **Don't** use Josefin Sans, square-only corners, lattice bands, 2px ink rules or tracked uppercase labels; the rejected print-style look stays rejected.
- **Don't** colour counts, headings or decoration green; green is action, location or done.
- **Don't** nest panels or put outlined boxes inside rows; one raised layer, rows divided by hairlines.
- **Don't** use mono for prose, names or labels.
- **Don't** introduce shadows beyond the rest and raised pair, or radii beyond 6/8/12 and the pill.
- **Don't** use glyph or emoji icons; icons are inline Lucide SVG.
