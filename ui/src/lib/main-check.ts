// The pull request against the current main on the review board (REQ-s7r2).
import { plural } from '#lib/format.ts';
import type { MainCheck } from '#lib/types.ts';

/** What the board says about a check: one sentence, whether it needs attention, and the conflicting files. */
export interface MainCheckText {
  text: string;
  /** Behind with conflicts, or not checked: shown with the alert icon. */
  attention: boolean;
  conflicts: string[];
}

/** The sentence under the pull request's title (REQ-s7r2 AC3, AC4). */
export function mainCheckText(check: MainCheck): MainCheckText {
  const behind = `${plural(check.commitsBehind, 'commit')} behind main`;
  switch (check.state) {
    case 'UpToDate':
      return { text: 'Up to date with main.', attention: false, conflicts: [] };
    case 'BehindClean':
      return { text: `${behind}, merges cleanly.`, attention: false, conflicts: [] };
    case 'BehindConflicts':
      return {
        text: `${behind}, conflicts in ${plural(check.conflicts.length, 'file')}. "Run again" on the run's page starts a new run on the current main.`,
        attention: true,
        conflicts: check.conflicts
      };
    default:
      return { text: `Not checked against main: ${check.reason ?? 'no reason given'}.`, attention: true, conflicts: [] };
  }
}
