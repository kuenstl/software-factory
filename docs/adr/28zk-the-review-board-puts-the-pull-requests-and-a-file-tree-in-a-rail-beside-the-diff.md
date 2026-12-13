# ADR-28zk: The review board puts the pull requests and a file tree in a rail beside the diff

- **Status:** Accepted; the pull request list in the rail superseded by ADR-jy5y
- **Date:** 2026-12-12
- **Requirements:** REQ-026, REQ-020
- **Supersedes:** the list of pull requests "above" the shown pull request in [ADR-0047](0047-review-board-files-viewed-one-pull-request.md)

## Context

A design review of the board at 1920 × 1080 found that it works against the reviewer's
task:

- The working column is capped at 72rem like every page, so the diff got about 790px
  of the screen and side by side wrapped almost every line.
- The pull request list, the layout buttons and the pull request's head stood above the
  first line of the diff (about 620px), so the code started below the first screen.
- A finding was a plain white row between diff lines with its severity as red text: it
  read as one more line of the diff, and Major and Minor differed only in colour.
- "Viewed" was a quiet button whose label did not change, so its state was hard to see.
- Unified and Side by side were two buttons for one on/off choice.
- The file list repeated each folder under every file and did not scale.

## Decision

- The review page uses the full width of the working column (no 72rem cap).
- A sticky rail on the left holds the open pull requests (as in ADR-0047, the runs of
  one ticket together) and, below them, the files of the shown pull request as a tree:
  one folding row per folder (mono, Slate), its files indented under it. Each file row
  carries a state dot (hollow: not viewed, green: viewed), the file name, its tier as a
  word and its open findings as a count. The shown pull request fills the rest of the
  width. On a narrow screen the rail stacks above it.
- The files are shown, in the tree and in the diff, folder by folder: folders in the
  order of their riskiest file, the files of a folder by their riskiest hunk. `j`/`k`
  follow that order.
- A file is marked viewed with a "Viewed" checkbox in its head.
- The layout is one toggle button, "Side by side", pressed when the diff is side by side.
- A finding is a callout inside the diff: its severity as a state indicator (a red dot
  for Critical and Major, a hollow ring for Minor and Info), the category as a Slate
  label above the reason, its state ("Open", "Will be posted", "Posted", "Dismissed") as a
  state indicator next to the buttons. An open Critical or Major finding takes the
  Problem Wash, an accepted or posted one the Green Wash, a dismissed one fades.

## Alternatives

- Keep the list above and only widen the page: the code would still start below the
  first screen, and every new pull request pushes it down again.
- Pull requests in a drop-down picker in the review head: hides the comparison of the runs
  of one ticket (REQ-026 AC10) behind a click.
- The file tree on the right of the diff, as some review tools do: the reviewer reads
  left to right, from where they are to the code; one rail on the left keeps both lists
  in one place.
- A fully nested folder tree: the factory's pull requests touch few files in few
  folders; one row per folder path is shorter and needs no recursion.

## Consequences

- The diff gets about 1,300px at 1920px wide; side by side becomes usable.
- Two lists share one rail; with many pull requests the rail scrolls on its own.
- The shown files are ordered by folder first, which can put a Medium file of a risky
  folder before a High file of another folder; the tier word in the tree keeps that visible.
