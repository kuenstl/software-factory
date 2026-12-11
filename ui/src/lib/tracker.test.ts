import { describe, expect, it } from 'vitest';
import { subTaskWord, trackerName } from './tracker';

describe('trackerName (REQ-039 AC10)', () => {
  it('trackerName_WhenTheTicketsAreGitHubIssues_ShouldNameGitHub', () => {
    expect(trackerName({ issueTracker: 'GitHubIssues' })).toBe('GitHub');
  });

  it('trackerName_WhenJiraOrAnOlderBackend_ShouldNameJira', () => {
    expect(trackerName({ issueTracker: 'Jira' })).toBe('Jira');
    expect(trackerName({ issueTracker: undefined })).toBe('Jira');
    expect(trackerName(null)).toBe('Jira');
  });
});

describe('subTaskWord', () => {
  it('subTaskWord_WhenOnGitHub_ShouldSaySubIssue', () => {
    expect([subTaskWord('GitHub'), subTaskWord('Jira')]).toEqual(['sub-issue', 'sub-task']);
  });
});
