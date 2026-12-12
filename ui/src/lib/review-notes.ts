// The agent's reason for each changed file on the review board (REQ-4gb8).
import type { BoardEntry, ChangeNote } from '#lib/types.ts';

/** The notes about one file, the run that opened the pull request first, then each review fix run that pushed. */
export function notesFor(entry: BoardEntry, path: string): ChangeNote[] {
  return (entry.changeNotes ?? []).filter((n) => n.path === path);
}

/** Says whose account a note is (REQ-4gb8 AC3): "Agent's note, run 7" or "Agent's note, fix run 9". */
export function noteLabel(note: ChangeNote): string {
  return `Agent's note, ${note.fixRun ? 'fix run' : 'run'} ${note.runId}`;
}

/** What a changed file without a note says. */
export const NO_NOTE = 'The agent gave no reason for this file.';
