import type { Me } from './types.ts';

/** Where the tickets live (REQ-039): Jira, or the issues of a GitHub repository. */
export type IssueTracker = 'Jira' | 'GitHub';

/** The tracker's name for the UI's words (REQ-039 AC10); Jira until the backend says otherwise. */
export function trackerName(me: Pick<Me, 'issueTracker'> | null | undefined): IssueTracker {
  return me?.issueTracker === 'GitHubIssues' ? 'GitHub' : 'Jira';
}

/** What a sub-task is called in the tracker: a Jira sub-task or a GitHub sub-issue. */
export function subTaskWord(tracker: IssueTracker): string {
  return tracker === 'GitHub' ? 'sub-issue' : 'sub-task';
}
