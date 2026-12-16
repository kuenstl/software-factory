import { describe, expect, it } from 'vitest';
import { approvalProgress, subIssuesText, subTaskWord, trackerName, withdrawnText, withdrawSpecText } from './tracker';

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
  it('approvalProgress_WhenANewFeatureHasNoIssueYet_ShouldSayItCreatesTheIssue', () => {
    expect(approvalProgress({ ticketKey: '', newFeature: true }, 'GitHub').text).toBe('Creating the issue in GitHub');
  });

  it('approvalProgress_WhenTheTicketHasAKey_ShouldSayItWritesTheComment', () => {
    // Sub-tasks follow with the plan (REQ-034 AC16, ADR-d6mj).
    expect(approvalProgress({ ticketKey: 'ACME-1', newFeature: false }, 'Jira').text).toBe('Writing the spec as a comment on ACME-1');
  });
});

describe('subIssuesText (REQ-034 AC16)', () => {
  const item = (summary: string) => ({ summary, key: null });

  it('subIssuesText_WhenThePlanHasTasksToWrite_ShouldCountThemPerTask', () => {
    expect(subIssuesText({ from: 'plan-tasks', items: [item('A'), item('B')], reason: null }, 'GitHub')).toBe('Creates 2 sub-issues in GitHub, one per task');
  });

  it('subIssuesText_WhenTheyComeFromRules_ShouldSayOnePerRule', () => {
    expect(subIssuesText({ from: 'rules', items: [item('A')], reason: null }, 'Jira')).toBe('Creates 1 sub-task in Jira, one per rule');
  });

  it('subIssuesText_WhenNoneAreWritten_ShouldSayWhy', () => {
    expect(subIssuesText({ from: 'plan-tasks', items: [], reason: 'The plan has 1 task, fewer than 2: a small change needs none.' }, 'Jira')).toBe(
      'No sub-tasks: The plan has 1 task, fewer than 2: a small change needs none'
    );
  });

  it('subIssuesText_WhenAWithdrawnApprovalWroteThemAll_ShouldSayApprovingAgainCreatesNone', () => {
    // REQ-034 AC18 (ADR-ky3x).
    expect(subIssuesText({ from: 'plan-tasks', items: [{ summary: 'A', key: 'ACME-110' }, { summary: 'B', key: 'ACME-111' }], reason: null }, 'Jira')).toBe(
      '2 sub-tasks are already in Jira; approving again creates none'
    );
  });

  it('subIssuesText_WhenTheWithdrawnPlanGotANewTask_ShouldCountTheNewOnesAndNameTheOldOnes', () => {
    // REQ-034 AC18 (ADR-v4w9).
    const items = [
      { summary: 'A', key: 'ACME-110' },
      { summary: 'C', key: null },
      { summary: 'B', key: 'ACME-111', noLongerInPlan: true },
    ];
    expect(subIssuesText({ from: 'plan-tasks', items, reason: null }, 'Jira')).toBe(
      'Creates 1 sub-task in Jira for the new task; 1 is already there; ACME-111 matches no task of the plan any more and stays in Jira: close it there if it is not needed'
    );
  });

  it('subIssuesText_WhenNoTaskIsLeftForTheOldOnes_ShouldSayWhyAndNameThem', () => {
    // REQ-034 AC18 (ADR-v4w9).
    const items = [
      { summary: 'A', key: 'ACME-110', noLongerInPlan: true },
      { summary: 'B', key: 'ACME-111', noLongerInPlan: true },
    ];
    expect(subIssuesText({ from: 'plan-tasks', items, reason: 'The plan has 1 task, fewer than 2: a small change needs none.' }, 'GitHub')).toBe(
      'No sub-issues: The plan has 1 task, fewer than 2: a small change needs none; ACME-110, ACME-111 match no task of the plan any more and stay in GitHub: close them there if they are not needed'
    );
  });
});

describe('withdrawing a spec (REQ-002 AC36)', () => {
  it('withdrawSpecText_WhenTheSpecIsApproved_ShouldSayItBecomesADraftAndTheCommentStays', () => {
    expect(withdrawSpecText('ACME-101', 'Jira')).toBe(
      'To chat about the spec again, withdraw the approval: it becomes a draft again, which you can send back to the agent. The spec comment on ACME-101 stays in Jira; approving again writes a new one.'
    );
  });

  it('withdrawnText_WhenTheApprovalWasWithdrawn_ShouldNameWhoAndPointToSendBack', () => {
    expect(withdrawnText('demo.developer', 'ACME-101', 'GitHub')).toBe(
      'demo.developer withdrew the approval. The earlier spec comment stays on ACME-101 in GitHub; approving again writes a new one that replaces it. To talk the rules over with the agent again, send the draft back.'
    );
  });
});
