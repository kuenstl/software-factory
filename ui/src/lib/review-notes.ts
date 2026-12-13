// The agent's reason for each changed file on the review board (REQ-4gb8).
import { languageOf, tokenizeLine, type Token } from '#lib/syntax.ts';
import type { BoardEntry, ChangeNote } from '#lib/types.ts';

/** The notes about one file, the run that opened the pull request first, then each review fix run that pushed. */
export function notesFor(entry: BoardEntry, path: string): ChangeNote[] {
  return (entry.changeNotes ?? []).filter((n) => n.path === path);
}

/** Says whose account a note is (REQ-4gb8 AC3): "Agent's note, run 7" or "Agent's note, fix run 9". */
export function noteLabel(note: ChangeNote): string {
  return `Agent's note, ${note.fixRun ? 'fix run' : 'run'} ${note.runId}`;
}

/** A run of a note: prose, or a `code` span with its syntax tokens in the file's language. */
export type NotePart = { kind: 'text'; text: string } | { kind: 'code'; tokens: Token[] };

/**
 * Splits a note at its backticks (REQ-4gb8 AC3): each `name` becomes a code span, highlighted as code of the
 * note's file. An unclosed backtick stays text. Text pieces only, never HTML (QUAL-004).
 */
export function noteParts(why: string, path: string): NotePart[] {
  const language = languageOf(path);
  const parts: NotePart[] = [];
  const pattern = /`([^`]+)`/g;
  let last = 0;
  for (const match of why.matchAll(pattern)) {
    if (match.index > last) parts.push({ kind: 'text', text: why.slice(last, match.index) });
    parts.push({ kind: 'code', tokens: tokenizeLine(match[1], language).tokens });
    last = match.index + match[0].length;
  }
  if (last < why.length) parts.push({ kind: 'text', text: why.slice(last) });
  return parts;
}
