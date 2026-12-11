import { describe, expect, it } from 'vitest';
import { chosenPullRequest, pullRequestHref } from './review-select';
import type { BoardEntry } from './types';

function entry(pullRequestId: number): BoardEntry {
  return { pullRequestId, title: 't', fromBranch: 'factory/x', toBranch: 'main', review: null, findings: [], ticketKey: null, promptVersion: null, night: null };
}

const board = [entry(3), entry(7)];
const at = (address: string) => new URL(address, 'http://localhost:5114');

describe('chosenPullRequest', () => {
  it('chosenPullRequest_WhenTheAddressNamesAnOpenPullRequest_ShouldChooseIt', () => {
    expect(chosenPullRequest(board, at('/review?pr=7'))).toBe(7);
  });

  it('chosenPullRequest_WhenAnOlderLinkEndsInItsAnchor_ShouldChooseIt', () => {
    expect(chosenPullRequest(board, at('/review#pr-7'))).toBe(7);
  });

  it('chosenPullRequest_WhenQueryAndAnchorDisagree_ShouldFollowTheQuery', () => {
    expect(chosenPullRequest(board, at('/review?pr=3#pr-7'))).toBe(3);
  });

  it('chosenPullRequest_WhenThePullRequestIsNotOpen_ShouldChooseTheFirst', () => {
    expect(chosenPullRequest(board, at('/review?pr=99'))).toBe(3);
    expect(chosenPullRequest(board, at('/review?pr=abc'))).toBe(3);
  });

  it('chosenPullRequest_WhenNothingIsChosen_ShouldChooseTheFirst', () => {
    expect(chosenPullRequest(board, at('/review'))).toBe(3);
  });

  it('chosenPullRequest_WhenTheBoardIsEmpty_ShouldBeNull', () => {
    expect(chosenPullRequest([], at('/review?pr=3'))).toBeNull();
  });
});

describe('pullRequestHref', () => {
  it('pullRequestHref_WhenGivenAPullRequest_ShouldPutItInTheQuery', () => {
    expect(pullRequestHref('/base/review', 7)).toBe('/base/review?pr=7');
  });
});
