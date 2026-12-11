import { describe, expect, it } from 'vitest';
import { subTaskWord, trackerName } from './tracker';

describe('trackerName (REQ-039)', () => {
  it('names GitHub when the backend takes its tickets from GitHub issues', () => {
    expect(trackerName({ issueTracker: 'GitHub' })).toBe('GitHub');
  });

  it('names Jira by default and for an older backend', () => {
    expect(trackerName({ issueTracker: 'Jira' })).toBe('Jira');
    expect(trackerName({ issueTracker: undefined })).toBe('Jira');
    expect(trackerName(null)).toBe('Jira');
  });
});

describe('subTaskWord', () => {
  it('calls sub-tasks sub-issues on GitHub', () => {
    expect([subTaskWord('GitHub'), subTaskWord('Jira')]).toEqual(['sub-issue', 'sub-task']);
  });
});
