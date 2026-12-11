import { describe, expect, it } from 'vitest';
import { fileList, lineNumber, marker, parseHunk, placeFindings, replacements, splitRows, step, wordDiff } from './diff';
import type { Finding, Hunk } from './types';

const HUNK = [
  '@@ -10 +10 @@ public sealed class Thermostat',
  ' {',
  '-  private static readonly TimeOnly NightEnd = new(6, 0);',
  '+  private static readonly TimeOnly NightEnd = new(5, 30);',
  '+  private const double Setback = 3.0;',
  ' }',
  '\\ No newline at end of file'
].join('\n');

function hunk(filePath: string, tier: Hunk['tier']): Hunk {
  return { filePath, tier, tierSource: 'reviewer', signals: [], categories: [], contextName: '', diff: '', context: '', specSection: '' };
}

function finding(hunkIndex: number, line: number, status: Finding['status'] = 'Open'): Finding {
  return { id: hunkIndex * 100 + line, hunkIndex, filePath: '', line, severity: 'Minor', reason: 'r', category: 'c', status, confidence: 'High' };
}

describe('parseHunk', () => {
  it('parseHunk_WhenGivenTheApiHunkText_ShouldNumberEveryLineOnItsSides', () => {
    const parsed = parseHunk(HUNK);

    expect(parsed).toMatchObject({ oldStart: 10, newStart: 10, header: 'public sealed class Thermostat' });
    expect(parsed.lines.map((l) => [l.kind, l.oldLine, l.newLine])).toEqual([
      ['context', 10, 10],
      ['removed', 11, null],
      ['added', null, 11],
      ['added', null, 12],
      ['context', 12, 13]
    ]);
    expect(parsed.lines[1].text).toBe('  private static readonly TimeOnly NightEnd = new(6, 0);');
  });

  it('parseHunk_WhenTheHeaderHasCounts_ShouldReadTheStarts', () => {
    const parsed = parseHunk('@@ -3,4 +5,6 @@\n+x\r\n');

    expect(parsed).toMatchObject({ oldStart: 3, newStart: 5, header: '' });
    expect(parsed.lines).toEqual([{ kind: 'added', text: 'x', oldLine: null, newLine: 5 }]);
  });

  it('parseHunk_WhenThereIsNoHeader_ShouldHaveNoLines', () => {
    expect(parseHunk('+not a hunk').lines).toEqual([]);
  });

  it('parseHunk_WhenALineLooksLikeAHeaderLater_ShouldKeepItAsALine', () => {
    expect(parseHunk('@@ -1 +1 @@\n @@ -9 +9 @@').lines).toEqual([{ kind: 'context', text: '@@ -9 +9 @@', oldLine: 1, newLine: 1 }]);
  });
});

describe('wordDiff', () => {
  it('wordDiff_WhenOneNumberChanged_ShouldHighlightOnlyTheChangedTokens', () => {
    const { before, after } = wordDiff('NightEnd = new(6, 0);', 'NightEnd = new(5, 30);');

    expect(before.filter((s) => s.changed).map((s) => s.text)).toEqual(['6', '0']);
    expect(after.filter((s) => s.changed).map((s) => s.text)).toEqual(['5', '30']);
    expect(after.map((s) => s.text).join('')).toBe('NightEnd = new(5, 30);');
  });

  it('wordDiff_WhenTheLinesAreEqual_ShouldHighlightNothing', () => {
    expect(wordDiff('a b', 'a b')).toEqual({ before: [{ text: 'a b', changed: false }], after: [{ text: 'a b', changed: false }] });
  });

  it('wordDiff_WhenTheLinesAreVeryLong_ShouldHighlightThemWhole', () => {
    const long = 'x '.repeat(400);
    const { after } = wordDiff(long, long + 'y');

    expect(after).toEqual([{ text: long + 'y', changed: true }]);
  });

  it('wordDiff_WhenALineIsEmpty_ShouldHaveNoSegments', () => {
    expect(wordDiff('', 'new')).toEqual({ before: [], after: [{ text: 'new', changed: true }] });
  });
});

describe('replacements and splitRows', () => {
  const lines = parseHunk(HUNK).lines;

  it('replacements_WhenRemovedLinesAreFollowedByAddedLines_ShouldPairThemInOrder', () => {
    expect([...replacements(lines)]).toEqual([
      [1, 2],
      [2, 1]
    ]);
  });

  it('splitRows_WhenLinesWereReplaced_ShouldPutRemovedLeftBesideAdded', () => {
    expect(splitRows(lines)).toEqual([
      { left: 0, right: 0 },
      { left: 1, right: 2 },
      { left: null, right: 3 },
      { left: 4, right: 4 }
    ]);
  });

  it('splitRows_WhenOnlyLinesWereRemoved_ShouldLeaveTheRightHalfEmpty', () => {
    expect(splitRows(parseHunk('@@ -1 +1 @@\n-a\n-b').lines)).toEqual([
      { left: 0, right: null },
      { left: 1, right: null }
    ]);
  });
});

describe('placeFindings', () => {
  it('placeFindings_WhenAFindingNamesANewLine_ShouldPutItBelowThatLine', () => {
    const lines = parseHunk(HUNK).lines;
    const onEleven = finding(0, 11);
    const outside = finding(0, 40);

    const { below, unplaced } = placeFindings(lines, [onEleven, outside]);

    expect([...below]).toEqual([[2, [onEleven]]]);
    expect(unplaced).toEqual([outside]);
  });
});

describe('fileList', () => {
  it('fileList_WhenAFileHasSeveralHunks_ShouldShowItsHighestTierOpenFindingsAndHunks', () => {
    const hunks = [hunk('src/A.cs', 'Medium'), hunk('tests/ATests.cs', 'Low'), hunk('src/A.cs', 'High')];
    const findings = [finding(0, 1), finding(2, 1), finding(2, 2, 'Dismissed'), finding(9, 1)];

    expect(fileList(hunks, findings)).toEqual([
      { path: 'src/A.cs', tier: 'High', openFindings: 2, firstHunk: 0, hunks: [0, 2] },
      { path: 'tests/ATests.cs', tier: 'Low', openFindings: 0, firstHunk: 1, hunks: [1] }
    ]);
  });
});

describe('step', () => {
  it('step_WhenNothingIsCurrent_ShouldStartAtTheEnd_ItMovesTowards', () => {
    expect([step(null, 3, 1), step(null, 3, -1)]).toEqual([0, 2]);
  });

  it('step_WhenAtAnEnd_ShouldStayThere', () => {
    expect([step(2, 3, 1), step(0, 3, -1), step(1, 3, 1)]).toEqual([2, 0, 2]);
  });

  it('step_WhenThereIsNothing_ShouldBeNull', () => {
    expect(step(null, 0, 1)).toBeNull();
  });
});

describe('lineNumber and marker', () => {
  it('lineNumber_WhenTheLineIsMissingOnASide_ShouldBeEmpty', () => {
    expect([lineNumber(null), lineNumber(7)]).toEqual(['', '7']);
  });

  it('marker_WhenGivenAKind_ShouldBePlusMinusOrSpace', () => {
    expect([marker('added'), marker('removed'), marker('context')]).toEqual(['+', '-', ' ']);
  });
});
