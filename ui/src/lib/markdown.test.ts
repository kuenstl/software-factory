import { describe, expect, it } from 'vitest';
import { inlineText, parseInline, parseMarkdown, type Block } from '#lib/markdown.ts';

const ISSUE = [
  '`HeadingSchedule` (`src/Acme.Thermostat/HeatingSchedule.cs`) grew over several releases into nested `if`/`else`',
  'blocks that nobody dares to touch.',
  '',
  '**Behaviour must not change.** This is a refactoring, not a feature.',
  '',
  "Today's schedule, for reference:",
  '',
  '| Day | Hours | Name | Target |',
  '| --- | --- | --- | --- |',
  '| Mon–Thu | 06–08, 17–22 | Comfort | base |',
  '| any, `HolidayMode` | all day | Holiday | 12 °C |',
  '',
  '## Acceptance criteria',
  '',
  '- Characterisation tests pin the current results of `TargetFor`',
  '  for every day of the week',
  '- `TargetFor` and `Describe` return the same results as before'
].join('\r\n');

const kinds = (blocks: Block[]) => blocks.map((b) => b.kind);

describe('Markdown issue bodies (REQ-039 AC11)', () => {
  it('parseMarkdown_WhenGivenAnIssueBody_ShouldReadParagraphsTableHeadingAndList', () => {
    expect(kinds(parseMarkdown(ISSUE))).toEqual(['paragraph', 'paragraph', 'paragraph', 'table', 'heading', 'list']);
  });

  it('parseMarkdown_WhenGivenATable_ShouldReadHeaderAndCellsWithoutPipes', () => {
    const table = parseMarkdown(ISSUE).find((b) => b.kind === 'table');
    if (table?.kind !== 'table') throw new Error('no table');
    expect(table.header.map(inlineText)).toEqual(['Day', 'Hours', 'Name', 'Target']);
    expect(table.rows.map((row) => row.map(inlineText))).toEqual([
      ['Mon–Thu', '06–08, 17–22', 'Comfort', 'base'],
      ['any, HolidayMode', 'all day', 'Holiday', '12 °C']
    ]);
    expect(table.rows[1][0]).toEqual([
      { kind: 'text', text: 'any, ' },
      { kind: 'code', text: 'HolidayMode' }
    ]);
  });

  it('parseMarkdown_WhenGivenAHeading_ShouldDropTheHashes', () => {
    const heading = parseMarkdown(ISSUE).find((b) => b.kind === 'heading');
    expect(heading).toEqual({ kind: 'heading', level: 2, inlines: [{ kind: 'text', text: 'Acceptance criteria' }] });
  });

  it('parseMarkdown_WhenAListItemContinuesOnTheNextLine_ShouldKeepItInTheItem', () => {
    const list = parseMarkdown(ISSUE).at(-1);
    if (list?.kind !== 'list') throw new Error('no list');
    expect(list.ordered).toBe(false);
    expect(list.items.map((item) => inlineText(item.inlines))).toEqual([
      'Characterisation tests pin the current results of TargetFor\nfor every day of the week',
      'TargetFor and Describe return the same results as before'
    ]);
  });

  it('parseInline_WhenGivenBoldAndCode_ShouldDropTheMarkers', () => {
    expect(parseInline('**Behaviour must not change.** See `x*y`.')).toEqual([
      { kind: 'strong', children: [{ kind: 'text', text: 'Behaviour must not change.' }] },
      { kind: 'text', text: ' See ' },
      { kind: 'code', text: 'x*y' },
      { kind: 'text', text: '.' }
    ]);
  });

  it('parseInline_WhenGivenEmphasisStrikeAndALink_ShouldReadEach', () => {
    expect(parseInline('*a* _b_ ~~c~~ [d](https://example.com/x)')).toEqual([
      { kind: 'em', children: [{ kind: 'text', text: 'a' }] },
      { kind: 'text', text: ' ' },
      { kind: 'em', children: [{ kind: 'text', text: 'b' }] },
      { kind: 'text', text: ' ' },
      { kind: 'del', children: [{ kind: 'text', text: 'c' }] },
      { kind: 'text', text: ' ' },
      { kind: 'link', url: 'https://example.com/x', children: [{ kind: 'text', text: 'd' }] }
    ]);
  });

  it('parseInline_WhenUnderscoresAreInsideAWordOrMarkersAreUnclosed_ShouldKeepThemAsText', () => {
    expect(parseInline('snake_case_name and 2 * 3 and **open')).toEqual([{ kind: 'text', text: 'snake_case_name and 2 * 3 and **open' }]);
  });

  it('parseInline_WhenGivenHtml_ShouldKeepItAsText', () => {
    expect(parseInline('<img src=x onerror=alert(1)>')).toEqual([{ kind: 'text', text: '<img src=x onerror=alert(1)>' }]);
  });

  it('parseMarkdown_WhenGivenAFencedBlock_ShouldKeepItsLinesVerbatim', () => {
    expect(parseMarkdown('```csharp\nif (a) { **b** }\n| x |\n```\nafter')).toEqual([
      { kind: 'code', language: 'csharp', text: 'if (a) { **b** }\n| x |' },
      { kind: 'paragraph', inlines: [{ kind: 'text', text: 'after' }] }
    ]);
  });

  it('parseMarkdown_WhenGivenNestedOrderedAndTaskLists_ShouldNestThem', () => {
    const [list] = parseMarkdown('1. one\n   - [x] done\n   - [ ] open\n2. two');
    if (list.kind !== 'list') throw new Error('no list');
    expect(list.ordered).toBe(true);
    expect(list.items).toHaveLength(2);
    const nested = list.items[0].children[0];
    if (nested.kind !== 'list') throw new Error('no nested list');
    expect(nested.items.map((item) => [inlineText(item.inlines), item.checked])).toEqual([
      ['done', true],
      ['open', false]
    ]);
  });

  it('parseMarkdown_WhenGivenAQuoteAndARule_ShouldReadThem', () => {
    expect(kinds(parseMarkdown('> quoted\n> more\n\n---\n\ntext'))).toEqual(['quote', 'rule', 'paragraph']);
  });

  it('parseMarkdown_WhenAPipeIsInProse_ShouldNotMakeATable', () => {
    expect(kinds(parseMarkdown('either a | b\nor c'))).toEqual(['paragraph']);
  });
});
