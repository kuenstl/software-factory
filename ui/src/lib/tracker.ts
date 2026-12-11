import type { Me } from './types.ts';

/** Where the tickets live (REQ-039): Jira, or the repository's GitHub issues. */
export type IssueTracker = 'Jira' | 'GitHub';

/** The tracker's name for the UI's words; Jira until the backend says otherwise. */
export function trackerName(me: Pick<Me, 'issueTracker'> | null | undefined): IssueTracker {
  return me?.issueTracker === 'GitHub' ? 'GitHub' : 'Jira';
}

/** What a sub-task is called in the tracker: a Jira sub-task or a GitHub sub-issue. */
export function subTaskWord(tracker: IssueTracker): string {
  return tracker === 'GitHub' ? 'sub-issue' : 'sub-task';
}
