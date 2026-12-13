// The review fix on the review board's post bar (REQ-nj7d AC2, AC7).
import { plural } from '#lib/format.ts';
import type { BoardEntry, Finding, RunStatus } from '#lib/types.ts';

/** What the post bar shows about a review fix: the button, why it is off, and the latest fix run. */
export interface FixOffer {
  /** The button's text; null when the configuration offers no fix or nothing is left to fix. */
  button: string | null;
  /** Whether the button can be pressed now. */
  enabled: boolean;
  /** Why the button is off, as the server says; null when it is on. */
  refusal: string | null;
  /** The latest fix run: its id and its state as a word; null before any. */
  latest: { runId: number; state: string } | null;
  /** Findings a review fix leaves to a person: those about the factory's acceptance files (REQ-nj7d AC10); null when none. */
  forPeople: string | null;
}

/** The latest review fix run's state as the post bar says it (REQ-nj7d AC7). */
export function fixState(status: RunStatus): string {
  switch (status) {
    case 'Planned':
      return 'planned';
    case 'Running':
      return 'running';
    case 'Succeeded':
      return 'pushed';
    case 'Cancelled':
      return 'cancelled';
    default:
      return 'failed';
  }
}

export function fixOffer(entry: BoardEntry): FixOffer {
  const fix = entry.fix;
  if (!fix) {
    return { button: null, enabled: false, refusal: null, latest: null, forPeople: null };
  }

  const latest = fix.latest ? { runId: fix.latest.id, state: fixState(fix.latest.status) } : null;
  // The findings a running fix took still count as left to fix until it pushes, so its button stays, switched off.
  const button = fix.leftToFix > 0 ? `Fix ${plural(fix.leftToFix, 'accepted finding')}` : null;
  const onAcceptance = fix.onAcceptanceFiles ?? 0;
  const forPeople =
    onAcceptance > 0
      ? `${plural(onAcceptance, 'accepted finding')} ${onAcceptance === 1 ? 'is' : 'are'} about the factory's acceptance files, which grade the runs: a review fix leaves ${onAcceptance === 1 ? 'it' : 'them'} to you.`
      : null;
  return { button, enabled: fix.refusal === null, refusal: fix.refusal, latest, forPeople };
}

/** The state word of a finding (REQ-026 AC12, REQ-nj7d AC6). */
export function findingState(finding: Finding): string {
  switch (finding.status) {
    case 'Accepted':
      return 'Will be posted';
    case 'Fixed':
      return finding.fixRunId ? `Fix pushed in run ${finding.fixRunId}` : 'Fix pushed';
    case 'Posted':
      // A posted finding stays posted; it names the review fix run that took it.
      return finding.fixRunId ? `Posted, fix run ${finding.fixRunId}` : 'Posted';
    default:
      return finding.status;
  }
}
