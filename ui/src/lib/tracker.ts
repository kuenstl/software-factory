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
  /** `noLongerInPlan`: written by an earlier approval for a task the plan no longer has (REQ-034 AC18, ADR-v4w9). */
  items: readonly { summary: string; key: string | null; noLongerInPlan?: boolean }[];
  /** Why approval writes none; `null` when it writes some. */
  reason: string | null;
}

/** What approving a plan writes, as its approval bar says it (REQ-034 AC16): "Creates 2 sub-tasks in Jira, one per task". */
export function subIssuesText(subIssues: PlanSubIssues, tracker: IssueTracker): string {
  const word = subTaskWord(tracker);
  const current = subIssues.items.filter((s) => !s.noLongerInPlan);
  const toWrite = current.filter((s) => s.key === null).length;
  const written = current.length - toWrite;
  let text: string;
  if (current.length === 0) {
    text = `No ${word}s: ${(subIssues.reason ?? '').replace(/\.$/, '')}`;
  } else if (toWrite === 0) {
    // An approval that was withdrawn wrote them all already; approving again writes none twice (REQ-034 AC18, ADR-ky3x).
    text = `${written} ${word}${written === 1 ? ' is' : 's are'} already in ${tracker}; approving again creates none`;
  } else if (written > 0) {
    // The plan changed after a withdrawn approval: its new tasks get new ones (ADR-v4w9).
    text = `Creates ${toWrite} ${word}${toWrite === 1 ? '' : 's'} in ${tracker} for the new ${toWrite === 1 ? 'task' : 'tasks'}; ${written} ${written === 1 ? 'is' : 'are'} already there`;
  } else {
    const per = subIssues.from === 'rules' ? 'rule' : 'task';
    text = `Creates ${toWrite} ${word}${toWrite === 1 ? '' : 's'} in ${tracker}, one per ${per}`;
  }

  return text + noLongerInPlanText(subIssues, tracker);
}

/**
 * The sub-issues an earlier approval wrote for tasks the plan no longer has (REQ-034 AC18, ADR-v4w9), as a clause
 * after what approval writes; empty when there are none. The factory leaves them in the tracker.
 */
export function noLongerInPlanText(subIssues: PlanSubIssues, tracker: IssueTracker): string {
  const keys = subIssues.items.filter((s) => s.noLongerInPlan).map((s) => s.key ?? s.summary);
  if (keys.length === 0) {
    return '';
  }

  const one = keys.length === 1;
  return `; ${keys.join(', ')} ${one ? 'matches' : 'match'} no task of the plan any more and ${one ? 'stays' : 'stay'} in ${tracker}: close ${one ? 'it' : 'them'} there if ${one ? 'it is' : 'they are'} not needed`;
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
