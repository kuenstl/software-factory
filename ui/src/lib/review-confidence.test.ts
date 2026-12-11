import { describe, expect, it } from 'vitest';
import { byConfidence, confidenceText, shownByDefault } from './review-confidence';
import type { BoardEntry, Finding, FindingConfidence, FindingStatus } from './types';

function finding(id: number, confidence: FindingConfidence, status: FindingStatus = 'Open'): Finding {
  return { id, hunkIndex: 0, filePath: 'a.cs', line: 1, severity: 'Minor', reason: 'r', category: 'bug risk', status, confidence };
}

function entry(findings: Finding[]): BoardEntry {
  return { pullRequestId: 1, title: 't', fromBranch: 'f', toBranch: 'main', review: null, findings, ticketKey: null, promptVersion: null, night: null };
}

describe('review confidence (REQ-007 AC14)', () => {
  it('shownByDefault_WhenAnOpenFindingIsLowConfidence_ShouldHideIt', () => {
    expect(shownByDefault(finding(1, 'Low'))).toBe(false);
    expect(shownByDefault(finding(2, 'Medium'))).toBe(true);
  });

  it('shownByDefault_WhenALowConfidenceFindingIsDecided_ShouldShowIt', () => {
    expect(shownByDefault(finding(1, 'Low', 'Accepted'))).toBe(true);
  });

  it('byConfidence_WhenLowFindingsAreNotAskedFor_ShouldLeaveThemOutAndCountThem', () => {
    const shown = byConfidence([entry([finding(1, 'Low'), finding(2, 'High')])], false);

    expect(shown.hidden).toBe(1);
    expect(shown.board[0].findings.map((f) => f.id)).toEqual([2]);
  });

  it('byConfidence_WhenLowFindingsAreAskedFor_ShouldKeepEveryFinding', () => {
    const shown = byConfidence([entry([finding(1, 'Low'), finding(2, 'High')])], true);

    expect(shown.hidden).toBe(1);
    expect(shown.board[0].findings).toHaveLength(2);
  });

  it('confidenceText_WhenTheReviewerIsNotSure_ShouldNameTheConfidence', () => {
    expect(confidenceText(finding(1, 'Medium'))).toBe('medium confidence');
    expect(confidenceText(finding(1, 'High'))).toBe('');
  });
});
