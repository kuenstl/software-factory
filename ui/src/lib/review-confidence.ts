import type { BoardEntry, Finding } from './types';

/** Whether the board shows a finding without being asked: all but an open low-confidence one (REQ-007 AC14). */
export function shownByDefault(finding: Finding): boolean {
  return !(finding.status === 'Open' && finding.confidence === 'Low');
}

/** The board with open low-confidence findings left out unless `showLow`, and how many were left out. */
export function byConfidence(board: BoardEntry[], showLow: boolean): { board: BoardEntry[]; hidden: number } {
  const hidden = board.reduce((sum, e) => sum + e.findings.filter((f) => !shownByDefault(f)).length, 0);
  if (showLow || hidden === 0) return { board, hidden };
  return { board: board.map((e) => ({ ...e, findings: e.findings.filter(shownByDefault) })), hidden };
}

/** "medium confidence" for a finding the reviewer is not sure of; empty for a high-confidence one. */
export function confidenceText(finding: Finding): string {
  return finding.confidence === 'High' ? '' : `${finding.confidence.toLowerCase()} confidence`;
}
