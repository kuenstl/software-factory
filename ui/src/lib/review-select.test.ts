import { describe, expect, it } from 'vitest';
import { legacyChoice, neighbours, pullRequestHref } from './review-select';
import type { BoardEntry } from './types';

function entry(pullRequestId: number): BoardEntry {
  return { pullRequestId, title: 't', fromBranch: 'factory/x', toBranch: 'main', review: null, findings: [], ticketKey: null, promptVersion: null, night: null };
}

const at = (address: string) => new URL(address, 'http://localhost:5114');

describe('legacyChoice', () => {
  it('legacyChoice_WhenTheQueryNamesAPullRequest_ShouldReturnIt', () => {
    expect(legacyChoice(at('/review?pr=7'))).toBe(7);
  });

  it('legacyChoice_WhenAnOlderLinkEndsInItsAnchor_ShouldReturnIt', () => {
    expect(legacyChoice(at('/review#pr-7'))).toBe(7);
  });

  it('legacyChoice_WhenQueryAndAnchorDisagree_ShouldFollowTheQuery', () => {
    expect(legacyChoice(at('/review?pr=3#pr-7'))).toBe(3);
  });

  it('legacyChoice_WhenTheAddressNamesNoPullRequest_ShouldBeNull', () => {
    expect(legacyChoice(at('/review'))).toBeNull();
    expect(legacyChoice(at('/review?pr=abc'))).toBeNull();
    expect(legacyChoice(at('/review#hunk=2'))).toBeNull();
  });
});

describe('pullRequestHref', () => {
  it('pullRequestHref_WhenGivenAPullRequest_ShouldPutItInThePath', () => {
    expect(pullRequestHref('/base/review', 7)).toBe('/base/review/7');
  });
});

describe('neighbours', () => {
  const board = [entry(3), entry(7), entry(9)];

  it('neighbours_WhenThePullRequestIsInTheMiddle_ShouldNameBoth', () => {
    expect(neighbours(board, 7)).toEqual({ previous: 3, next: 9 });
  });

  it('neighbours_WhenThePullRequestIsAtAnEnd_ShouldNameOnlyTheOther', () => {
    expect(neighbours(board, 3)).toEqual({ previous: null, next: 7 });
    expect(neighbours(board, 9)).toEqual({ previous: 7, next: null });
  });

  it('neighbours_WhenThePullRequestIsNotOpen_ShouldNameNone', () => {
    expect(neighbours(board, 99)).toEqual({ previous: null, next: null });
  });
});
