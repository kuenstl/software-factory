// The critic rounds before the pull request and what they left to a person (REQ-mj26 AC9, AC10).
import { plural } from '#lib/format.ts';
import type { CriticRound, Escalation, Finding } from '#lib/types.ts';

/** One round as the run's page lists it: "Round 1: fixed; the critics kept 1 finding, 0 sent to fix". */
export function roundLine(round: CriticRound): string {
  const outcome = `Round ${round.round}: ${round.outcome}`;
  return round.reviewed ? `${outcome}; the critics kept ${plural(round.kept, 'finding')}, ${round.sentToFix} sent to fix` : outcome;
}

/** One escalation as text: the finding with its file and line, then why a person must decide it. */
export function escalationLine(escalation: Escalation): string {
  return escalation.filePath === ''
    ? `Needs a person: ${escalation.why}`
    : `Needs a person: ${escalation.filePath} line ${escalation.line} (${escalation.category}): ${escalation.finding} (${escalation.why})`;
}

/** What a finding's row says about it beyond the reviewer's reason; null when nothing. */
export function findingNote(finding: Finding): string | null {
  if (finding.escalation) {
    return `Needs a person: ${finding.escalation}`;
  }

  return finding.status === 'Posted' && finding.actedOn ? 'Acted on: its lines changed after it was posted' : null;
}
