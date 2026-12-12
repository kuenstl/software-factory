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

/** What an approval is writing to the tracker now (REQ-002 AC27): a sentence and, while sub-tasks are created, how many are done. */
export interface ApprovalProgress {
  text: string;
  done: number;
  total: number;
}

/**
 * The approval's step, read from the refinement as live updates bring it: each created sub-task is
 * saved with its key at once, so the keys say how far it got. A new feature gets its issue first.
 */
export function approvalProgress(
  refinement: { ticketKey: string; newFeature: boolean; subTasks: readonly { jiraKey: string | null }[] },
  tracker: IssueTracker
): ApprovalProgress {
  const total = refinement.subTasks.length;
  const done = refinement.subTasks.filter((s) => s.jiraKey !== null).length;
  if (refinement.newFeature && refinement.ticketKey === '') {
    return { text: `Creating the issue in ${tracker}`, done: 0, total };
  }

  if (done < total) {
    return { text: `Creating ${subTaskWord(tracker)}s in ${tracker}: ${done} of ${total} done`, done, total };
  }

  return { text: `Writing the spec as a comment on ${refinement.ticketKey}`, done, total };
}
