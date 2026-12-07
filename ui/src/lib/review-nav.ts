// Keyboard navigation between findings on the review board (REQ-026 AC5): pure, so it is tested
// apart from the page.

/** Where a finding stands in page order, and whether it still waits for a decision. */
export interface Spot {
  id: number;
  /** Position of its hunk among all hunks on the board. */
  hunk: number;
  /** Its line, or `UNPLACED` for a finding drawn above the hunk's lines because its line is not in the diff. */
  line: number;
  open: boolean;
}

/** A place on the board: a finding's spot, or the top of a hunk (`line` `HUNK_TOP`, `id` -1). */
export type Cursor = Pick<Spot, 'id' | 'hunk' | 'line'>;

/** Sort keys below every real line: the top of a hunk, then the findings shown above its lines. */
export const HUNK_TOP = -1;
export const UNPLACED = 0;

const after = (a: Cursor, b: Cursor) => a.hunk - b.hunk || a.line - b.line || a.id - b.id;

/** The top of a hunk: `n` from there goes to the hunk's first open finding. */
export function hunkTop(hunk: number): Cursor {
  return { hunk, line: HUNK_TOP, id: -1 };
}

/**
 * The first open finding after the cursor in page order, wrapping round to the first one; `null` when
 * none is open. The cursor's own finding is skipped even when it is still open, so `n` always moves on.
 */
export function nextOpen(spots: Spot[], cursor: Cursor | null): Spot | null {
  const open = spots.filter((s) => s.open).sort(after);
  if (cursor === null) return open[0] ?? null;
  return open.find((s) => after(s, cursor) > 0) ?? open.find((s) => s.id !== cursor.id) ?? null;
}
