import { describe, expect, it } from 'vitest';
import { noteLabel, notesFor } from './review-notes.ts';
import type { BoardEntry, ChangeNote } from './types.ts';

const note = (path: string, runId: number, fixRun = false): ChangeNote => ({ path, why: `why ${path}`, runId, fixRun });

const entry = (changeNotes: ChangeNote[] | null | undefined): BoardEntry => ({
  pullRequestId: 1,
  title: 't',
  fromBranch: 'factory/ACME-101-1',
  toBranch: 'main',
  review: null,
  findings: [],
  ticketKey: 'ACME-101',
  promptVersion: 'v1',
  night: null,
  changeNotes
});

describe('notesFor', () => {
  it('notesFor_WhenTheRunAndAFixRunNamedTheFile_ShouldGiveBothInOrder', () => {
    const notes = notesFor(entry([note('a.cs', 1), note('b.cs', 1), note('a.cs', 2, true)]), 'a.cs');

    expect(notes.map((n) => n.runId)).toEqual([1, 2]);
  });

  it('notesFor_WhenTheEntryHasNoNotes_ShouldGiveNone', () => {
    expect(notesFor(entry(undefined), 'a.cs')).toEqual([]);
    expect(notesFor(entry(null), 'a.cs')).toEqual([]);
  });
});

describe('noteLabel', () => {
  it('noteLabel_WhenARunWroteIt_ShouldNameTheRun', () => {
    expect(noteLabel(note('a.cs', 7))).toBe("Agent's note, run 7");
  });

  it('noteLabel_WhenAReviewFixRunWroteIt_ShouldSayFixRun', () => {
    expect(noteLabel(note('a.cs', 9, true))).toBe("Agent's note, fix run 9");
  });
});
