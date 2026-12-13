import { describe, expect, it } from 'vitest';
import { inboxGroups, keyWidth } from './inbox.ts';
import type { AttentionItem, StageCount } from './types.ts';

function item(stage: number | null, subject: string, stageNumeral = stage === null ? '!' : 'I'): AttentionItem {
  return { kind: 'Refine', stage, stageNumeral, subject, detail: '', action: 'Refine', ticketKey: null, runId: null, page: '' };
}

const stages: StageCount[] = [
  { stage: 1, numeral: 'I', name: 'Refine', count: 2 },
  { stage: 3, numeral: 'III', name: 'Implementation', count: 1 },
];

describe('inboxGroups', () => {
  it('groups items by stage in their order, the factory first, and names each group', () => {
    const groups = inboxGroups([item(null, 'factory/'), item(1, 'ACME-1'), item(1, 'ACME-2'), item(3, 'ACME-9', 'III')], stages);

    expect(groups.map((g) => [g.numeral, g.name, g.items.map((i) => i.subject)])).toEqual([
      ['!', 'Factory', ['factory/']],
      ['I', 'Refine', ['ACME-1', 'ACME-2']],
      ['III', 'Implementation', ['ACME-9']],
    ]);
  });

  it('gives no group to a stage without items', () => {
    expect(inboxGroups([], stages)).toEqual([]);
  });

  it('names a stage the API did not list by its numeral', () => {
    expect(inboxGroups([item(4, 'PR #3', 'IV')], stages)[0].name).toBe('Stage IV');
  });
});

describe('keyWidth', () => {
  it('fits the longest key so that it stays on one line', () => {
    expect(keyWidth([item(1, 'THERMOSTATDEMO-34'), item(1, 'New')])).toBe(17);
  });

  it('keeps at least 7 and at most 20 characters', () => {
    expect([keyWidth([item(1, 'New')]), keyWidth([item(1, 'A'.repeat(40))]), keyWidth([])]).toEqual([7, 20, 7]);
  });
});
