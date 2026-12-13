// The "Needs you" inbox (REQ-016): its items grouped by stage, and the width of its key column.
import type { AttentionItem, StageCount } from './types.ts';

/** The items of one stage, or of the factory's own problems (`stage` null), with the header the inbox shows. */
export interface InboxGroup {
  stage: number | null;
  numeral: string;
  name: string;
  items: AttentionItem[];
}

/**
 * The items grouped by stage, in the order the API gives them (configuration and tokens first, then stage I to IV;
 * REQ-016 AC3, AC8). A stage without items has no group. The names come from the API's stages.
 */
export function inboxGroups(items: readonly AttentionItem[], stages: readonly StageCount[]): InboxGroup[] {
  const groups: InboxGroup[] = [];
  for (const item of items) {
    let group = groups.find((g) => g.stage === item.stage);
    if (!group) {
      const stage = stages.find((s) => s.stage === item.stage);
      group = { stage: item.stage, numeral: item.stageNumeral, name: item.stage === null ? 'Factory' : (stage?.name ?? `Stage ${item.stageNumeral}`), items: [] };
      groups.push(group);
    }

    group.items.push(item);
  }

  return groups;
}

/** The narrowest and widest key column, in characters of the mono font. */
const KEY_MIN = 7;
const KEY_MAX = 20;

/**
 * The width of the key column in `ch`: as wide as the longest subject, so that every key stays on one line and
 * every detail starts at the same place (REQ-016 AC8); between 7 and 20 characters.
 */
export function keyWidth(items: readonly AttentionItem[]): number {
  const longest = Math.max(0, ...items.map((i) => i.subject.length));
  return Math.min(KEY_MAX, Math.max(KEY_MIN, longest));
}
