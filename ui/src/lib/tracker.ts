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

/** What an approval is writing to the tracker now (REQ-002 AC27). */
export interface ApprovalProgress {
  text: string;
}

/**
 * The approval's step, read from the refinement as live updates bring it: a new feature gets its issue first,
 * then the spec is written as a comment. Sub-tasks follow when the plan is approved (REQ-034 AC16, ADR-d6mj).
 */
export function approvalProgress(refinement: { ticketKey: string; newFeature: boolean }, tracker: IssueTracker): ApprovalProgress {
  if (refinement.newFeature && refinement.ticketKey === '') {
    return { text: `Creating the issue in ${tracker}` };
  }

  return { text: `Writing the spec as a comment on ${refinement.ticketKey}` };
}

/** What a plan's approval writes to the tracker, or wrote (REQ-034 AC16). */
export interface PlanSubIssues {
  /** `plan-tasks`, `rules` or `none`, as `sub-issues.yaml` spells it. */
  from: string;
  items: readonly { summary: string; key: string | null }[];
  /** Why approval writes none; `null` when it writes some. */
  reason: string | null;
}

/** What approving a plan writes, as its approval bar says it (REQ-034 AC16): "Creates 2 sub-tasks in Jira, one per task". */
export function subIssuesText(subIssues: PlanSubIssues, tracker: IssueTracker): string {
  const count = subIssues.items.length;
  if (count === 0) {
    return `No ${subTaskWord(tracker)}s: ${(subIssues.reason ?? '').replace(/\.$/, '')}`;
  }

  // An approval that was withdrawn wrote them all already; approving again writes none (REQ-034 AC18, ADR-ky3x).
  if (subIssues.items.every((s) => s.key !== null)) {
    return `${count} ${subTaskWord(tracker)}${count === 1 ? ' is' : 's are'} already in ${tracker}; approving again creates none`;
  }

  const per = subIssues.from === 'rules' ? 'rule' : 'task';
  return `Creates ${count} ${subTaskWord(tracker)}${count === 1 ? '' : 's'} in ${tracker}, one per ${per}`;
}

/**
 * What withdrawing a spec's approval does, said before a person does it (REQ-002 AC36, ADR-r836): the spec becomes a
 * draft again that can go back to the chat; the spec comment stays in the tracker and approving again writes a new one.
 */
export function withdrawSpecText(ticketKey: string, tracker: IssueTracker): string {
  return `To chat about the spec again, withdraw the approval: it becomes a draft again, which you can send back to the agent. The spec comment on ${ticketKey} stays in ${tracker}; approving again writes a new one.`;
}

/** What a draft whose approval was withdrawn says above the Definition of Ready (REQ-002 AC36, ADR-r836). */
export function withdrawnText(withdrawnBy: string, ticketKey: string, tracker: IssueTracker): string {
  return `${withdrawnBy} withdrew the approval. The earlier spec comment stays on ${ticketKey} in ${tracker}; approving again writes a new one that replaces it. To talk the rules over with the agent again, send the draft back.`;
}
