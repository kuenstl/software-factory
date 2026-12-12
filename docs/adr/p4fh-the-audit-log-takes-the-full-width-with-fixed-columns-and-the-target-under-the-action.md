# ADR-p4fh: The audit log takes the full width with fixed columns and the target under the action

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-009, REQ-020

## Context

A design review of the audit log at about 1366px wide found that it fights its one job,
reading down who did what:

- The table used the browser's automatic layout. Every `code` may break anywhere, so the
  Action column shrank to about four characters and `refinement.scenario-check` ran down
  seven lines; one entry was up to 200px tall.
- Details hold paths, method signatures and commit hashes without a space. They set the
  table's minimum width, so the table grew wider than its panel, the last column was cut
  off and the panel scrolled sideways.
- The column was capped at 72rem like every page, though the log is the widest table of
  the factory.
- Five columns for four short values and one long one: Target is a few words ("run 6",
  "ACME-105") but took a column of its own.

## Decision

- The audit log page uses the full width of the working column, as the review board does
  (ADR-28zk).
- The table has a fixed layout: When 11.5rem, Who 10rem, Action and target 18.5rem (the
  longest action, `refinement.scenario-check`, on one line), Details the rest. Every cell
  may wrap anywhere, so no value makes the table wider than its panel.
- The target sits under the action in its cell, in 14px Slate; the column is headed
  "Action and target". Four columns instead of five.
- Rows pad 8px vertically instead of 12px: a log is read in bulk.
- At 860px and below every entry is one block: the time on top in 14px mono, then who,
  action and target, details, all in one column (the stacked table's left key column was
  too narrow for a timestamp and overlapped it).

## Alternatives

- Only allow Details to wrap anywhere and keep the automatic layout: tried; the browser
  then gave Action and Target their full width and squeezed Details to about 200px.
- Cut long values with an ellipsis: an audit log that hides part of what happened is
  worse than a tall row.
- Group the entries by day and show only the time: fewer repeated dates, but a day row
  between entries changes what a row of the table is; left for later.

## Consequences

- No sideways scrolling; at 1366px wide Details gets about 370px, at 1920px about 900px.
- Long values break in the middle of a word, which is fine for paths and hashes.
- A long action added later wraps inside its column rather than widening it.
