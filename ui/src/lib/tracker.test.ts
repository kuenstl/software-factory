import { describe, expect, it } from 'vitest';
import { approvalProgress, subTaskWord, trackerName } from './tracker';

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

describe('approvalProgress (REQ-002 AC27)', () => {
  const sub = (jiraKey: string | null) => ({ jiraKey });

  it('approvalProgress_WhenANewFeatureHasNoIssueYet_ShouldSayItCreatesTheIssue', () => {
    expect(approvalProgress({ ticketKey: '', newFeature: true, subTasks: [sub(null)] }, 'GitHub').text).toBe('Creating the issue in GitHub');
  });

  it('approvalProgress_WhenSomeSubTasksAreCreated_ShouldCountThem', () => {
    expect(approvalProgress({ ticketKey: 'X-1', newFeature: false, subTasks: [sub('#12'), sub(null), sub(null)] }, 'GitHub')).toEqual({
      text: 'Creating sub-issues in GitHub: 1 of 3 done',
      done: 1,
      total: 3
    });
  });

  it('approvalProgress_WhenEverySubTaskIsCreated_ShouldSayItWritesTheComment', () => {
    expect(approvalProgress({ ticketKey: 'ACME-1', newFeature: false, subTasks: [sub('ACME-2')] }, 'Jira').text).toBe('Writing the spec as a comment on ACME-1');
  });
});
