import { describe, expect, it } from 'vitest';
import { escalationLine, findingNote, roundLine } from '#lib/critic-rounds.ts';
import type { CriticRound, Escalation, Finding } from '#lib/types.ts';

const round = (r: Partial<CriticRound>): CriticRound => ({ round: 0, outcome: 'reviewed', reviewed: true, kept: 2, sentToFix: 1, agentNotes: [], ...r });
const finding = (f: Partial<Finding>): Finding => ({
  id: 1,
  hunkIndex: 0,
  filePath: 'src/A.cs',
  line: 3,
  severity: 'Minor',
  reason: 'No test.',
  category: 'missing tests',
  status: 'Open',
  confidence: 'High',
  ...f
});

describe('roundLine', () => {
  it('roundLine_WhenTheCriticsReviewed_ShouldCountTheFindings', () => {
    expect(roundLine(round({}))).toBe('Round 0: reviewed; the critics kept 2 findings, 1 sent to fix');
  });

  it('roundLine_WhenTheRoundChangedNothing_ShouldOnlySayWhatHappened', () => {
    expect(roundLine(round({ round: 1, outcome: 'changed nothing', reviewed: false }))).toBe('Round 1: changed nothing');
  });
});

describe('escalationLine', () => {
  it('escalationLine_WhenAboutAFinding_ShouldNameFileLineAndWhy', () => {
    const e: Escalation = { filePath: 'src/A.cs', line: 13, category: 'spec deviation', finding: 'Ends at 05:00.', why: 'about the spec or intent, not the code' };
    expect(escalationLine(e)).toBe('Needs a person: src/A.cs line 13 (spec deviation): Ends at 05:00. (about the spec or intent, not the code)');
  });

  it('escalationLine_WhenAboutTheRun_ShouldGiveOnlyWhy', () => {
    expect(escalationLine({ filePath: '', line: 0, category: '', finding: '', why: 'round 1 changed tests: tests/A.cs' })).toBe('Needs a person: round 1 changed tests: tests/A.cs');
  });
});

describe('findingNote', () => {
  it('findingNote_WhenEscalated_ShouldSayWhyAPersonDecides', () => {
    expect(findingNote(finding({ escalation: 'still reported after 2 rounds' }))).toBe('Needs a person: still reported after 2 rounds');
  });

  it('findingNote_WhenPostedAndActedOn_ShouldSaySo', () => {
    expect(findingNote(finding({ status: 'Posted', actedOn: true }))).toBe('Acted on: its lines changed after it was posted');
  });

  it('findingNote_WhenNothingToSay_ShouldBeNull', () => {
    expect(findingNote(finding({}))).toBeNull();
  });
});
