import { describe, expect, it } from 'vitest';
import { hunkTop, nextOpen, UNPLACED, type Spot } from './review-nav';

const spot = (id: number, hunk: number, line: number, open = true): Spot => ({ id, hunk, line, open });
const F1 = spot(1, 0, 13);
const F2 = spot(2, 1, 41);
const F3 = spot(3, 1, 50);

describe('nextOpen', () => {
  it('nextOpen_WhenNothingIsCurrent_ShouldBeTheFirstOpenFinding', () => {
    expect(nextOpen([F3, F2, F1], null)).toBe(F1);
  });

  it('nextOpen_WhenTheCurrentFindingWasDecided_ShouldGoOnFromWhereItStood', () => {
    const decided = { ...F2, open: false };

    expect(nextOpen([F1, decided, F3], F2)).toBe(F3);
  });

  it('nextOpen_WhenAtTheLastOpenFinding_ShouldWrapToTheFirst', () => {
    expect(nextOpen([F1, F2, F3], F3)).toBe(F1);
  });

  it('nextOpen_WhenTheOnlyOpenFindingIsCurrent_ShouldBeNull', () => {
    expect(nextOpen([F1, { ...F2, open: false }], F1)).toBeNull();
  });

  it('nextOpen_WhenAtTheTopOfAHunk_ShouldBeThatHunksFirstOpenFinding', () => {
    expect(nextOpen([F1, F2, F3], hunkTop(1))).toBe(F2);
  });

  it('nextOpen_WhenNoneIsOpen_ShouldBeNull', () => {
    expect(nextOpen([{ ...F1, open: false }], null)).toBeNull();
  });
});

describe('nextOpen with findings shown above the lines', () => {
  it('nextOpen_WhenAFindingIsShownAboveTheLines_ShouldComeBeforeThePlacedOnes', () => {
    const placed = spot(7, 2, 12);
    const above = spot(8, 2, UNPLACED);

    expect(nextOpen([placed, above], hunkTop(2))).toBe(above);
    expect(nextOpen([placed, above], above)).toBe(placed);
  });
});
