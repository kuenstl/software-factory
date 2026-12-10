// The diff view of the review board (REQ-026, ADR-0026): pure functions over the hunk text the API
// returns. Everything here produces plain strings; the page renders them as text only (QUAL-004).
import type { Finding, Hunk, RiskTier } from './types';

export type LineKind = 'context' | 'added' | 'removed';

/** One line of a hunk with its line numbers; `null` where the line does not exist on that side. */
export interface DiffLine {
  kind: LineKind;
  text: string;
  oldLine: number | null;
  newLine: number | null;
}

export interface ParsedHunk {
  oldStart: number;
  newStart: number;
  /** The text after the second `@@`, often the enclosing type or member. */
  header: string;
  lines: DiffLine[];
}

const HUNK_HEADER = /^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@ ?(.*)$/;

/** Reads `@@ -old +new @@ header` and the lines after it. Text before the header and `\ No newline` are skipped. */
export function parseHunk(diff: string): ParsedHunk {
  const parsed: ParsedHunk = { oldStart: 0, newStart: 0, header: '', lines: [] };
  let oldLine = 0;
  let newLine = 0;
  let started = false;
  for (const raw of diff.replace(/\r/g, '').split('\n')) {
    const header = HUNK_HEADER.exec(raw);
    if (!started && header) {
      parsed.oldStart = oldLine = Number(header[1]);
      parsed.newStart = newLine = Number(header[2]);
      parsed.header = header[3].trim();
      started = true;
      continue;
    }

    if (!started || raw.length === 0) {
      continue;
    }

    const text = raw.slice(1);
    switch (raw[0]) {
      case '+':
        parsed.lines.push({ kind: 'added', text, oldLine: null, newLine: newLine++ });
        break;
      case '-':
        parsed.lines.push({ kind: 'removed', text, oldLine: oldLine++, newLine: null });
        break;
      case ' ':
        parsed.lines.push({ kind: 'context', text, oldLine: oldLine++, newLine: newLine++ });
        break;
      default:
        break; // "\ No newline at end of file"
    }
  }

  return parsed;
}

/** A piece of a changed line; `changed` pieces are highlighted. */
export interface Segment {
  text: string;
  changed: boolean;
}

/** Above this many token pairs the whole line counts as changed: keeps the comparison cheap. */
const MAX_TOKEN_PAIRS = 40_000;

/** Words, runs of white space, and single other characters. */
function tokens(line: string): string[] {
  return line.match(/\w+|\s+|[^\w\s]/g) ?? [];
}

/** Joins neighbouring tokens with the same `changed` into one segment. */
function segments(parts: string[], changed: boolean[]): Segment[] {
  const result: Segment[] = [];
  parts.forEach((text, i) => {
    const last = result.at(-1);
    if (last && last.changed === changed[i]) {
      last.text += text;
    } else {
      result.push({ text, changed: changed[i] });
    }
  });
  return result;
}

/**
 * The words that differ between a removed line and the added line that replaces it: tokens outside
 * the longest common token sequence are changed (REQ-026 AC1).
 */
export function wordDiff(before: string, after: string): { before: Segment[]; after: Segment[] } {
  const a = tokens(before);
  const b = tokens(after);
  if (a.length * b.length > MAX_TOKEN_PAIRS) {
    return { before: segments(a, a.map(() => true)), after: segments(b, b.map(() => true)) };
  }

  // lengths[i][j]: length of the longest common sequence of a[i..] and b[j..].
  const lengths = Array.from({ length: a.length + 1 }, () => new Array<number>(b.length + 1).fill(0));
  for (let i = a.length - 1; i >= 0; i--) {
    for (let j = b.length - 1; j >= 0; j--) {
      lengths[i][j] = a[i] === b[j] ? lengths[i + 1][j + 1] + 1 : Math.max(lengths[i + 1][j], lengths[i][j + 1]);
    }
  }

  const changedA = a.map(() => true);
  const changedB = b.map(() => true);
  let i = 0;
  let j = 0;
  while (i < a.length && j < b.length) {
    if (a[i] === b[j]) {
      changedA[i++] = false;
      changedB[j++] = false;
    } else if (lengths[i + 1][j] >= lengths[i][j + 1]) {
      i++;
    } else {
      j++;
    }
  }

  return { before: segments(a, changedA), after: segments(b, changedB) };
}

/**
 * Pairs each removed line with the added line that replaces it: in a run of removed lines followed by
 * added lines, the first removed with the first added, and so on. Maps both indexes to each other.
 */
export function replacements(lines: DiffLine[]): Map<number, number> {
  const pairs = new Map<number, number>();
  let i = 0;
  while (i < lines.length) {
    if (lines[i].kind !== 'removed') {
      i++;
      continue;
    }

    const removedFrom = i;
    while (i < lines.length && lines[i].kind === 'removed') i++;
    const addedFrom = i;
    while (i < lines.length && lines[i].kind === 'added') i++;
    const count = Math.min(addedFrom - removedFrom, i - addedFrom);
    for (let k = 0; k < count; k++) {
      pairs.set(removedFrom + k, addedFrom + k);
      pairs.set(addedFrom + k, removedFrom + k);
    }
  }

  return pairs;
}

/** One row of the side-by-side layout: indexes into the hunk's lines, `null` for an empty half. */
export interface SplitRow {
  left: number | null;
  right: number | null;
}

/** Context lines fill both halves; a run of removed lines goes left beside the added lines that follow it (REQ-026 AC2). */
export function splitRows(lines: DiffLine[]): SplitRow[] {
  const rows: SplitRow[] = [];
  let i = 0;
  while (i < lines.length) {
    if (lines[i].kind === 'context') {
      rows.push({ left: i, right: i });
      i++;
      continue;
    }

    const removed: number[] = [];
    const added: number[] = [];
    while (i < lines.length && lines[i].kind === 'removed') removed.push(i++);
    while (i < lines.length && lines[i].kind === 'added') added.push(i++);
    for (let k = 0; k < Math.max(removed.length, added.length); k++) {
      rows.push({ left: removed[k] ?? null, right: added[k] ?? null });
    }
  }

  return rows;
}

/**
 * Which line each finding sits below: the line whose new line number it names (REQ-026 AC3). Findings
 * whose line is not in the hunk are `unplaced` and shown above the lines.
 */
export function placeFindings<T extends Pick<Finding, 'line'>>(lines: DiffLine[], findings: T[]): { below: Map<number, T[]>; unplaced: T[] } {
  const below = new Map<number, T[]>();
  const unplaced: T[] = [];
  for (const finding of findings) {
    const index = lines.findIndex((l) => l.newLine === finding.line);
    if (index < 0) {
      unplaced.push(finding);
    } else {
      below.set(index, [...(below.get(index) ?? []), finding]);
    }
  }

  return { below, unplaced };
}

const TIER_RANK: Record<RiskTier, number> = { Low: 0, Medium: 1, High: 2 };

/** A row of the file list (REQ-026 AC4). */
export interface FileEntry {
  path: string;
  tier: RiskTier;
  openFindings: number;
  /** Index of the file's first hunk in the review's order. */
  firstHunk: number;
  /** Indexes of all the file's hunks, in the review's order (REQ-026 AC4). */
  hunks: number[];
}

/** Every file of the review, in the order of its first hunk, with its highest tier and its open findings. */
export function fileList(hunks: Hunk[], findings: Finding[]): FileEntry[] {
  const files = new Map<string, FileEntry>();
  hunks.forEach((hunk, index) => {
    const file = files.get(hunk.filePath);
    if (!file) {
      files.set(hunk.filePath, { path: hunk.filePath, tier: hunk.tier, openFindings: 0, firstHunk: index, hunks: [index] });
      return;
    }

    file.hunks.push(index);
    if (TIER_RANK[hunk.tier] > TIER_RANK[file.tier]) {
      file.tier = hunk.tier;
    }
  });
  for (const finding of findings) {
    const file = finding.status === 'Open' ? files.get(hunks[finding.hunkIndex]?.filePath ?? '') : undefined;
    if (file) file.openFindings++;
  }

  return [...files.values()];
}

/** The next (`step` 1) or previous (`step` -1) index in `0..count-1`, staying at the ends; the first one when nothing is current. */
export function step(current: number | null, count: number, by: 1 | -1): number | null {
  if (count === 0) return null;
  if (current === null) return by === 1 ? 0 : count - 1;
  return Math.min(count - 1, Math.max(0, current + by));
}

/** The text of a line number cell: empty where the line does not exist on that side. */
export function lineNumber(n: number | null): string {
  return n === null ? '' : String(n);
}

/** The marker in front of a line: `+`, `-` or a space, so colour is never the only signal. */
export function marker(kind: LineKind): string {
  return kind === 'added' ? '+' : kind === 'removed' ? '-' : ' ';
}
