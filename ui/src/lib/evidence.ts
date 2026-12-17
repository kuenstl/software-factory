// A run's evidence bundle in words (REQ-j3p3): what its page and the review board say about it.
import type { BoardEvidence, Evidence, EvidenceCheck } from '#lib/types.ts';

/** A file the run did not produce and why, from "path: reason" (AC3). */
export interface MissingFile {
  path: string;
  reason: string;
}

/** Splits the run page's "path: reason" lines; a line without a reason keeps the whole text as its path. */
export function missingFiles(evidence: Evidence): MissingFile[] {
  return evidence.missing.map((line) => {
    const at = line.indexOf(': ');
    return at < 0 ? { path: line, reason: '' } : { path: line.slice(0, at), reason: line.slice(at + 2) };
  });
}

/** What the section says instead of the hash when the run has no bundle (AC11); `null` when it has one. */
export function noBundleText(evidence: Evidence): string | null {
  switch (evidence.state) {
    case 'Written':
      return null;
    case 'Pending':
      return 'Written when the run ends.';
    case 'Refused':
      return evidence.refusal ?? 'Not stored.';
    case 'Before':
      return 'This run ended before evidence bundles existed.';
    case 'Removed':
      return evidence.sha256
        ? `Removed on ${removedOn(evidence)}: the run is older than the factory keeps run files. Its SHA-256 was ${evidence.sha256}.`
        : `Removed on ${removedOn(evidence)}: the run is older than the factory keeps run files.`;
  }
}

/** The day the run's files were removed (REQ-h8t7 AC4), as `2026-12-16`; empty when they are kept. */
export function removedOn(evidence: Evidence): string {
  return evidence.state === 'Removed' ? (evidence.removedAt ?? '').slice(0, 10) : '';
}

/** The zip's size in bytes, KB or MB, one decimal past bytes. */
export function fileSize(bytes: number): string {
  if (bytes < 1024) {
    return `${bytes} bytes`;
  }

  const kb = bytes / 1024;
  return kb < 1024 ? `${kb.toFixed(1)} KB` : `${(kb / 1024).toFixed(1)} MB`;
}

/** The check's result beside the hash (AC7): "Intact" or "Changed after it was written". */
export function checkText(check: EvidenceCheck): string {
  return check.intact ? 'Intact' : 'Changed after it was written';
}

/** The download name of a run's evidence bundle, as the backend names it. */
export function evidenceFileName(runId: number): string {
  return `run-${runId}-evidence.zip`;
}

/** How the review board names a run's evidence (AC12): "run 7" or "fix run 9". */
export function boardRunLabel(evidence: BoardEvidence): string {
  return `${evidence.fixRun ? 'fix run' : 'run'} ${evidence.runId}`;
}
