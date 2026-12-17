import { describe, expect, it } from 'vitest';
import { boardRunLabel, checkText, evidenceFileName, fileSize, missingFiles, noBundleText, removedOn } from './evidence.ts';
import type { Evidence } from './types.ts';

const written: Evidence = { state: 'Written', sha256: 'ab'.repeat(32), writtenAt: '2026-12-15T23:00:00Z', size: 2048, missing: [], refusal: null };

describe('evidence bundle (REQ-j3p3)', () => {
  it('missingFiles_WhenLinesHoldAReason_ShouldSplitPathAndReason', () => {
    expect(missingFiles({ ...written, missing: ['result/patch.diff: The run produced no patch.', 'odd'] })).toEqual([
      { path: 'result/patch.diff', reason: 'The run produced no patch.' },
      { path: 'odd', reason: '' }
    ]);
  });

  it('noBundleText_WhenTheRunHasNoBundle_ShouldSayWhy', () => {
    expect(noBundleText(written)).toBeNull();
    expect(noBundleText({ ...written, state: 'Pending' })).toBe('Written when the run ends.');
    expect(noBundleText({ ...written, state: 'Before' })).toBe('This run ended before evidence bundles existed.');
    expect(noBundleText({ ...written, state: 'Refused', refusal: "Not stored: it would contain the value of the secret 'x'." })).toBe(
      "Not stored: it would contain the value of the secret 'x'."
    );
    expect(noBundleText({ ...written, state: 'Refused', refusal: null })).toBe('Not stored.');
  });

  it('noBundleText_WhenTheRunsFilesWereRemoved_ShouldSayWhenAndKeepTheHash', () => {
    const removed: Evidence = { ...written, state: 'Removed', size: null, removedAt: '2026-12-16T03:00:00Z' };

    expect(noBundleText(removed)).toBe(`Removed on 2026-12-16: the run is older than the factory keeps run files. Its SHA-256 was ${written.sha256}.`);
    expect(noBundleText({ ...removed, sha256: null })).toBe('Removed on 2026-12-16: the run is older than the factory keeps run files.');
    expect(removedOn(removed)).toBe('2026-12-16');
    expect(removedOn(written)).toBe('');
  });

  it('fileSize_WhenGivenBytes_ShouldUseBytesKbOrMb', () => {
    expect(fileSize(900)).toBe('900 bytes');
    expect(fileSize(2048)).toBe('2.0 KB');
    expect(fileSize(5 * 1024 * 1024 + 100 * 1024)).toBe('5.1 MB');
  });

  it('checkText_WhenChecked_ShouldSayIntactOrChanged', () => {
    expect(checkText({ intact: true, mismatches: [], checkedAt: '' })).toBe('Intact');
    expect(checkText({ intact: false, mismatches: ['result/patch.diff'], checkedAt: '' })).toBe('Changed after it was written');
  });

  it('evidenceFileNameAndBoardRunLabel_WhenGivenARun_ShouldNameIt', () => {
    expect(evidenceFileName(7)).toBe('run-7-evidence.zip');
    expect(boardRunLabel({ runId: 7, fixRun: false, shortSha256: '0a1b2c3d4e5f' })).toBe('run 7');
    expect(boardRunLabel({ runId: 9, fixRun: true, shortSha256: '0a1b2c3d4e5f' })).toBe('fix run 9');
  });
});
