import { describe, expect, it } from 'vitest';
import { compareRuns, folderTree, foldableRepeats, groupByTicket, isTestPath, repeats, reviewTree, splitPath } from './review-groups';
import type { BoardEntry, Finding, FindingStatus, Hunk } from './types';

const hunk = (filePath: string, diff: string): Hunk => ({
  filePath,
  tier: 'Medium',
  tierSource: 'zone: Production code.',
  signals: [],
  categories: [],
  contextName: '',
  diff,
  context: '',
  specSection: ''
});

const finding = (id: number, status: FindingStatus): Finding => ({
  id,
  hunkIndex: 0,
  filePath: 'a.cs',
  line: 1,
  severity: 'Major',
  reason: 'r',
  category: 'bug risk',
  confidence: 'High',
  status
});

const entry = (pullRequestId: number, ticketKey: string | null, hunks: Hunk[], findings: Finding[] = [], promptVersion: string | null = 'v1'): BoardEntry => ({
  pullRequestId,
  title: `PR ${pullRequestId}`,
  fromBranch: `factory/${pullRequestId}`,
  toBranch: 'main',
  review: { reviewedAt: '2026-12-10T05:00:00Z', droppedFindings: 0, hunks },
  findings,
  ticketKey,
  promptVersion,
  night: '2026-12-10'
});

const A = hunk('src/A.cs', '@@ -1 +1 @@\n-a\n+b');
const B = hunk('src/B.cs', '@@ -1 +1 @@\n-c\n+d');
const B2 = hunk('src/B.cs', '@@ -1 +1 @@\n-c\n+e');

describe('groupByTicket', () => {
  it('groupByTicket_WhenTwoRunsShareATicket_ShouldGroupThemWhereTheFirstStood', () => {
    const board = [entry(3, 'ACME-1', [A]), entry(2, 'ACME-2', [A]), entry(1, 'ACME-1', [A])];

    const groups = groupByTicket(board);

    expect(groups.map((g) => g.ticketKey)).toEqual(['ACME-1', 'ACME-2']);
    expect(groups[0].entries.map((e) => e.pullRequestId)).toEqual([3, 1]);
  });

  it('groupByTicket_WhenTheRunIsUnknown_ShouldLetEachPullRequestStandAlone', () => {
    const groups = groupByTicket([entry(2, null, [A]), entry(1, null, [A])]);

    expect(groups).toHaveLength(2);
  });
});

describe('repeats', () => {
  it('repeats_WhenALaterRunHasTheSameHunk_ShouldNameTheEarlierPullRequest', () => {
    const [group] = groupByTicket([entry(2, 'ACME-1', [A, B]), entry(1, 'ACME-1', [A, B2])]);

    expect(repeats(group, group.entries[1])).toEqual([2, null]);
  });

  it('repeats_WhenTheRunIsTheFirstOfItsTicket_ShouldNameNothing', () => {
    const [group] = groupByTicket([entry(2, 'ACME-1', [A]), entry(1, 'ACME-1', [A])]);

    expect(repeats(group, group.entries[0])).toEqual([null]);
  });
});

describe('foldableRepeats', () => {
  it('foldableRepeats_WhenARepeatedHunkHasNoFindings_ShouldFoldUnderTheEarlierPullRequest', () => {
    const [group] = groupByTicket([entry(2, 'ACME-1', [A]), entry(1, 'ACME-1', [A])]);

    expect(foldableRepeats(group, group.entries[1])).toEqual([2]);
  });

  it('foldableRepeats_WhenTheRepeatedHunksFindingWasDecided_ShouldStillNotFold', () => {
    const [group] = groupByTicket([entry(2, 'ACME-1', [A]), entry(1, 'ACME-1', [A], [finding(7, 'Accepted')])]);

    expect(foldableRepeats(group, group.entries[1])).toEqual([null]);
  });
});

describe('compareRuns', () => {
  it('compareRuns_WhenTwoRunsDiffer_ShouldCountOpenFindingsHunksAndRepeats', () => {
    const [group] = groupByTicket([
      entry(2, 'ACME-1', [A, B], [finding(1, 'Open'), finding(2, 'Dismissed')], 'v1'),
      entry(1, 'ACME-1', [A, B2], [], 'v2')
    ]);

    expect(compareRuns(group)).toEqual([
      { pullRequestId: 2, promptVersion: 'v1', openFindings: 1, hunks: 2, same: 0 },
      { pullRequestId: 1, promptVersion: 'v2', openFindings: 0, hunks: 2, same: 1 }
    ]);
  });
});

describe('splitPath', () => {
  it('splitPath_WhenThePathHasFolders_ShouldSplitOffTheFileName', () => {
    expect(splitPath('src/Acme/Thermostat.cs')).toEqual({ name: 'Thermostat.cs', folder: 'src/Acme/' });
  });

  it('splitPath_WhenThePathIsAFileName_ShouldHaveNoFolder', () => {
    expect(splitPath('README.md')).toEqual({ name: 'README.md', folder: '' });
  });
});

describe('folderTree', () => {
  const file = (path: string) => ({ path });

  it('folderTree_WhenFilesShareAFolder_ShouldGroupThemWhereTheFirstStood', () => {
    const tree = folderTree([file('src/A.cs'), file('tests/ATests.cs'), file('src/B.cs')]);

    expect(tree.map((g) => g.folder)).toEqual(['src/', 'tests/']);
    expect(tree[0].files.map((f) => f.path)).toEqual(['src/A.cs', 'src/B.cs']);
    expect(tree[1].files.map((f) => f.path)).toEqual(['tests/ATests.cs']);
  });

  it('folderTree_WhenAFileIsAtTheRoot_ShouldPutItInAFolderWithoutName', () => {
    expect(folderTree([file('README.md')])).toEqual([{ folder: '', files: [file('README.md')] }]);
  });

  it('folderTree_WhenThereAreNoFiles_ShouldBeEmpty', () => {
    expect(folderTree([])).toEqual([]);
  });
});

describe('isTestPath', () => {
  it('isTestPath_WhenThePathIsATestFolderProjectOrName_ShouldBeTrue', () => {
    const paths = [
      'tests/Acme.Thermostat.Tests/Steps/HeatingDemandSteps.cs',
      'src/Acme.Thermostat.Tests/SetbackTests.cs',
      'ui/src/lib/diff.test.ts',
      'ui/e2e/review.spec.ts',
      'pkg/setback_test.go',
      'app/test_setback.py',
      'src/main/java/SetbackTest.java',
      'Features/NightSetback.feature'
    ];

    expect(paths.filter(isTestPath)).toEqual(paths);
  });

  it('isTestPath_WhenThePathIsProductionCode_ShouldBeFalse', () => {
    const paths = ['src/Acme.Thermostat/Setback.cs', 'src/Testing/Latest.cs', 'docs/testing.md', 'src/Contest.cs'];

    expect(paths.filter(isTestPath)).toEqual([]);
  });
});

describe('reviewTree', () => {
  const file = (path: string) => ({ path });
  const shape = (paths: string[], withFindings: string[]) =>
    reviewTree(paths.map(file), new Set(withFindings)).map((g) => [g.folder, g.files.map((f) => f.path)]);

  it('reviewTree_WhenFilesHaveFindingsOrAreTests_ShouldPutFindingsFirstAndTestsLast', () => {
    expect(shape(['tests/ASteps.cs', 'src/A.cs', 'src/B.cs', 'src/C.cs'], ['src/B.cs'])).toEqual([
      ['src/', ['src/B.cs']],
      ['src/', ['src/A.cs', 'src/C.cs']],
      ['tests/', ['tests/ASteps.cs']]
    ]);
  });

  it('reviewTree_WhenATestFileHasAFinding_ShouldLeaveTheOtherTestsBelow', () => {
    expect(shape(['tests/ASteps.cs', 'tests/BTests.cs', 'src/A.cs'], ['tests/BTests.cs'])).toEqual([
      ['tests/', ['tests/BTests.cs']],
      ['src/', ['src/A.cs']],
      ['tests/', ['tests/ASteps.cs']]
    ]);
  });

  it('reviewTree_WhenNoFileHasAFinding_ShouldKeepTheRiskOrderWithTestsLast', () => {
    expect(shape(['src/A.feature', 'src/High.cs', 'lib/Low.cs'], [])).toEqual([
      ['src/', ['src/High.cs']],
      ['lib/', ['lib/Low.cs']],
      ['src/', ['src/A.feature']]
    ]);
  });
});
