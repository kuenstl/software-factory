import { describe, expect, it } from 'vitest';
import { loadLayout, loadMarks, saveLayout, saveMarks, type KeyValueStore } from './review-marks';

function store(): KeyValueStore & { data: Map<string, string> } {
  const data = new Map<string, string>();
  return { data, getItem: (k) => data.get(k) ?? null, setItem: (k, v) => void data.set(k, v) };
}

describe('layout', () => {
  it('loadLayout_WhenNothingIsSaved_ShouldBeUnified', () => {
    expect(loadLayout(store())).toBe('unified');
  });

  it('loadLayout_WhenSplitWasSaved_ShouldBeSplit', () => {
    const s = store();
    saveLayout(s, 'split');

    expect(loadLayout(s)).toBe('split');
  });
});

describe('marks', () => {
  const at = '2026-12-07T03:00:00Z';

  it('loadMarks_WhenSavedForTheSameReview_ShouldReturnTheViewedFiles', () => {
    const s = store();
    saveMarks(s, 7, at, new Set(['src/B.cs', 'src/A.cs']));

    expect([...loadMarks(s, 7, at)]).toEqual(['src/A.cs', 'src/B.cs']);
  });

  it('loadMarks_WhenThePullRequestWasReviewedAgain_ShouldReturnNone', () => {
    const s = store();
    saveMarks(s, 7, at, new Set(['src/A.cs']));

    expect(loadMarks(s, 7, '2026-12-08T03:00:00Z').size).toBe(0);
  });

  it('loadMarks_WhenTheMarksBelongToAnotherPullRequest_ShouldReturnNone', () => {
    const s = store();
    saveMarks(s, 7, at, new Set(['src/A.cs']));

    expect(loadMarks(s, 8, at).size).toBe(0);
  });

  it('loadMarks_WhenTheSavedValueIsUnreadable_ShouldReturnNone', () => {
    const s = store();
    s.setItem('factory.review.viewed.7', '{not json');

    expect(loadMarks(s, 7, at).size).toBe(0);
  });

  it('loadMarks_WhenOnlyHunkMarksOfTheOldBoardAreSaved_ShouldReturnNone', () => {
    const s = store();
    s.setItem('factory.review.reviewed.7', JSON.stringify({ reviewedAt: at, hunks: [0, 1] }));

    expect(loadMarks(s, 7, at).size).toBe(0);
  });
});
