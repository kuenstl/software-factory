import { describe, expect, it } from 'vitest';
import { parseHunk } from './diff';
import { highlightLines, highlightSentence, highlightText, languageOf, languageOfFence, mergePieces, tokenizeLine, type Token } from './syntax';

const kinds = (tokens: Token[]) => tokens.filter((t) => t.kind !== 'plain').map((t) => [t.kind, t.text]);
const cs = languageOf('src/Acme.Thermostat/Thermostat.cs');

describe('languageOf', () => {
  it('languageOf_WhenGivenKnownExtensions_ShouldNameTheLanguage', () => {
    expect(['a/B.cs', 'x.tsx', 'build/x.csproj', 'factory/risk-zones.yaml', 'a.JSON'].map((p) => languageOf(p)?.name)).toEqual(['C#', 'TypeScript', 'XML', 'YAML', 'JSON']);
  });

  it('languageOf_WhenTheExtensionIsUnknown_ShouldBeNull', () => {
    expect([languageOf('README'), languageOf('notes.txt')]).toEqual([null, null]);
  });
});

describe('languageOfFence', () => {
  it('languageOfFence_WhenGivenExtensionsOrLanguageNames_ShouldNameTheLanguage', () => {
    expect(['cs', 'csharp', 'C#', 'bash', 'typescript title="x"', 'yaml', 'gherkin'].map((i) => languageOfFence(i)?.name)).toEqual([
      'C#',
      'C#',
      'C#',
      'Shell',
      'TypeScript',
      'YAML',
      'Gherkin'
    ]);
  });

  it('languageOfFence_WhenTheInfoIsEmptyOrUnknown_ShouldBeNull', () => {
    expect([languageOfFence(''), languageOfFence('text'), languageOfFence('  ')]).toEqual([null, null, null]);
  });
});

describe('tokenizeLine', () => {
  it('tokenizeLine_WhenGivenCSharp_ShouldMarkKeywordsTypesNumbersAndComments', () => {
    const { tokens } = tokenizeLine('  private static readonly TimeOnly NightEnd = new(6, 0); // morning', cs);

    expect(kinds(tokens)).toEqual([
      ['keyword', 'private'],
      ['keyword', 'static'],
      ['keyword', 'readonly'],
      ['type', 'TimeOnly'],
      ['type', 'NightEnd'],
      ['keyword', 'new'],
      ['number', '6'],
      ['number', '0'],
      ['comment', '// morning']
    ]);
  });

  it('tokenizeLine_WhenTheTextIsJoined_ShouldGiveBackTheLine', () => {
    const line = 'var s = $"{a} \\" b" + @"c""d" + \'x\'; /* c */ y';
    expect(tokenizeLine(line, cs).tokens.map((t) => t.text).join('')).toBe(line);
  });

  it('tokenizeLine_WhenAStringHoldsCommentMarks_ShouldKeepItAString', () => {
    expect(kinds(tokenizeLine('var url = "http://x/*y";', cs).tokens)).toEqual([
      ['keyword', 'var'],
      ['string', '"http://x/*y"']
    ]);
  });

  it('tokenizeLine_WhenACSharpVerbatimStringDoublesItsQuote_ShouldEndAtTheRealQuote', () => {
    expect(kinds(tokenizeLine('@"a""b" x', cs).tokens)).toEqual([['string', '@"a""b"']]);
  });

  it('tokenizeLine_WhenABlockCommentStaysOpen_ShouldCarryItToTheNextLine', () => {
    const first = tokenizeLine('int a; /* starts', cs);
    const second = tokenizeLine('still */ int b;', cs, first.state);

    expect(first.state.inBlock).toBe(true);
    expect(kinds(second.tokens)).toEqual([
      ['comment', 'still */'],
      ['keyword', 'int']
    ]);
    expect(second.state.inBlock).toBe(false);
  });

  it('tokenizeLine_WhenANumberIsPartOfAName_ShouldNotMarkIt', () => {
    expect(kinds(tokenizeLine('x2 = 3.5f;', languageOf('a.cs')).tokens)).toEqual([['number', '3.5f']]);
  });

  it('tokenizeLine_WhenGivenYaml_ShouldMarkKeysCommentsAndLiterals', () => {
    const yaml = languageOf('factory/risk-zones.yaml');

    expect(kinds(tokenizeLine('  - path: "src/**" # production', yaml).tokens)).toEqual([
      ['key', 'path'],
      ['string', '"src/**"'],
      ['comment', '# production']
    ]);
    expect(kinds(tokenizeLine('autoPost: true', yaml).tokens)).toEqual([
      ['key', 'autoPost'],
      ['keyword', 'true']
    ]);
  });

  it('tokenizeLine_WhenAYamlValueHoldsAHash_ShouldNotStartAComment', () => {
    expect(kinds(tokenizeLine('color: a#b', languageOf('x.yml')).tokens)).toEqual([['key', 'color']]);
  });

  it('tokenizeLine_WhenGivenXml_ShouldMarkTagsAttributesAndValues', () => {
    expect(kinds(tokenizeLine('<PackageReference Include="xunit" Version="2.9.0" />', languageOf('a.csproj')).tokens)).toEqual([
      ['tag', '<PackageReference'],
      ['key', 'Include'],
      ['string', '"xunit"'],
      ['key', 'Version'],
      ['string', '"2.9.0"'],
      ['tag', '/>']
    ]);
  });

  it('tokenizeLine_WhenGivenJson_ShouldTellKeysFromValues', () => {
    expect(kinds(tokenizeLine('"name": "ui", "n": 3, "ok": true', languageOf('package.json')).tokens)).toEqual([
      ['key', '"name"'],
      ['string', '"ui"'],
      ['key', '"n"'],
      ['number', '3'],
      ['key', '"ok"'],
      ['keyword', 'true']
    ]);
  });

  it('tokenizeLine_WhenTheLanguageIsUnknown_ShouldKeepTheLinePlain', () => {
    expect(tokenizeLine('if (x) // y', null).tokens).toEqual([{ text: 'if (x) // y', kind: 'plain' }]);
  });
});

describe('highlightLines', () => {
  it('highlightLines_WhenAnAddedLineOpensABlockComment_ShouldNotColourTheRemovedSide', () => {
    const lines = parseHunk(['@@ -1 +1 @@', '+/* opened', '-int old;', '+int added;'].join('\n')).lines;

    const tokens = highlightLines(lines, cs);

    expect(tokens[1].old[0]).toEqual({ text: 'int', kind: 'keyword' });
    expect(tokens[2].new).toEqual([{ text: 'int added;', kind: 'comment' }]);
  });
});

describe('mergePieces', () => {
  it('mergePieces_WhenAChangedWordSplitsAToken_ShouldKeepBothKindAndChange', () => {
    const tokens: Token[] = [
      { text: 'new', kind: 'keyword' },
      { text: '(', kind: 'plain' },
      { text: '5', kind: 'number' },
      { text: ');', kind: 'plain' }
    ];

    expect(mergePieces(tokens, [{ text: 'new(', changed: false }, { text: '5', changed: true }, { text: ');', changed: false }])).toEqual([
      { text: 'new', kind: 'keyword', changed: false },
      { text: '(', kind: 'plain', changed: false },
      { text: '5', kind: 'number', changed: true },
      { text: ');', kind: 'plain', changed: false }
    ]);
  });
});

describe('review findings on the tokenizer', () => {
  it('tokenizeLine_WhenAShellHashIsInsideAWord_ShouldNotStartAComment', () => {
    expect(kinds(tokenizeLine('echo ${#arr[@]} items # count', languageOf('run.sh')).tokens)).toEqual([
      ['keyword', 'echo'],
      ['comment', '# count']
    ]);
  });

  it('tokenizeLine_WhenGoHasARawString_ShouldReadItWithoutEscapes', () => {
    expect(kinds(tokenizeLine('re := `a"b\\` + x', languageOf('main.go')).tokens)).toEqual([['string', '`a"b\\`']]);
  });

  it('tokenizeLine_WhenCSharpHasARawStringLiteral_ShouldEndAtTheSameQuotes', () => {
    expect(kinds(tokenizeLine('var j = """{"a": 1}""" + y;', cs).tokens)).toEqual([
      ['keyword', 'var'],
      ['string', '"""{"a": 1}"""']
    ]);
  });

  it('tokenizeLine_WhenPowerShellKeywordsAreCapitalised_ShouldStillMarkThem', () => {
    expect(kinds(tokenizeLine('ForEach ($x in $y) { If ($x) {} }', languageOf('setup.ps1')).tokens)).toEqual([
      ['keyword', 'ForEach'],
      ['keyword', 'in'],
      ['keyword', 'If']
    ]);
  });
});

describe('highlightText', () => {
  it('highlightText_WhenABlockCommentSpansLines_ShouldCarryItOver', () => {
    const lines = highlightText('/* a\nb */ int c;', cs);

    expect(lines[0].tokens).toEqual([{ text: '/* a', kind: 'comment' }]);
    expect(kinds(lines[1].tokens)).toEqual([
      ['comment', 'b */'],
      ['keyword', 'int']
    ]);
  });
});

describe('second review findings on the tokenizer', () => {
  it('highlightLines_WhenAnAddedLineCommentsOutContext_ShouldColourTheContextOnTheNewSideOnly', () => {
    const lines = parseHunk(['@@ -1 +1 @@', '+/*', ' int a;', '+*/'].join('\n')).lines;

    const [, context] = highlightLines(lines, cs);

    expect(context.new).toEqual([{ text: 'int a;', kind: 'comment' }]);
    expect(context.old[0]).toEqual({ text: 'int', kind: 'keyword' });
  });

  it('tokenizeLine_WhenAYamlValueHasAnApostrophe_ShouldKeepItTextAndFindTheComment', () => {
    expect(kinds(tokenizeLine("description: don't retry # flaky", languageOf('a.yaml')).tokens)).toEqual([
      ['key', 'description'],
      ['comment', '# flaky']
    ]);
  });

  it('tokenizeLine_WhenAShellWordHasAnApostrophe_ShouldKeepItText', () => {
    expect(kinds(tokenizeLine("echo don't 'quoted'", languageOf('a.sh')).tokens)).toEqual([
      ['keyword', 'echo'],
      ['string', "'quoted'"]
    ]);
  });
});

describe('highlightText with line numbers', () => {
  it('highlightText_WhenLinesStartWithTheirNumber_ShouldKeepTheNumberApart', () => {
    const [line] = highlightText('35:     int a = 1;', cs, true);

    expect(line.number).toBe('35: ');
    expect(kinds(line.tokens)).toEqual([
      ['keyword', 'int'],
      ['number', '1']
    ]);
  });
});

describe('Markdown specs', () => {
  const md = languageOf('spec.md');

  it('tokenizeLine_WhenGivenAHeading_ShouldMarkTheWholeLine', () => {
    expect(tokenizeLine('### Rule 1: The target is lowered at night', md).tokens).toEqual([{ text: '### Rule 1: The target is lowered at night', kind: 'key' }]);
  });

  it('tokenizeLine_WhenGivenAGherkinBullet_ShouldMarkTheMarkerTheLeadingStepWordAndCode', () => {
    expect(kinds(tokenizeLine('- Given a target of 20 °C, when it is `05:59`, Then it is 17', md).tokens)).toEqual([
      ['tag', '- '],
      ['keyword', 'Given'],
      ['string', '`05:59`']
    ]);
  });
});

describe('GitHub issue bodies as Markdown (REQ-039 AC11)', () => {
  const md = languageOf('issue.md');

  it('tokenizeLine_WhenGivenATableRow_ShouldMarkThePipesAndKeepTheCells', () => {
    expect(kinds(tokenizeLine('| Mon–Thu | 08–17 | Away | base − 2 °C |', md).tokens)).toEqual([
      ['comment', '|'],
      ['comment', '|'],
      ['comment', '|'],
      ['comment', '|'],
      ['comment', '|']
    ]);
  });

  it('tokenizeLine_WhenGivenATableRule_ShouldMarkTheWholeLine', () => {
    expect(tokenizeLine('| --- | :---: | ---: |', md).tokens).toEqual([{ text: '| --- | :---: | ---: |', kind: 'comment' }]);
  });

  it('tokenizeLine_WhenGivenBoldText_ShouldMarkItAndNotAListMarker', () => {
    expect(kinds(tokenizeLine('**Behaviour must not change.** This is a refactoring.', md).tokens)).toEqual([['key', '**Behaviour must not change.**']]);
    expect(kinds(tokenizeLine('* an item', md).tokens)).toEqual([['tag', '* ']]);
  });

  it('tokenizeLine_WhenAPipeIsInsideProse_ShouldKeepItPlain', () => {
    expect(kinds(tokenizeLine('either a | b', md).tokens)).toEqual([]);
  });
});

describe('third review findings on the tokenizer', () => {
  const md = languageOf('spec.md');

  it('highlightText_WhenNotNumbered_ShouldKeepATimeAtTheStartOfALine', () => {
    const [line] = highlightText('06:30 lowers the target', md);

    expect(line.number).toBe('');
    expect(line.tokens.map((t) => t.text).join('')).toBe('06:30 lowers the target');
  });

  it('tokenizeLine_WhenGivenAFeatureFile_ShouldMarkCommentsTagsAndStepWords', () => {
    const feature = languageOf('tests/Acceptance/Features/ReviewDiffView.feature');

    expect(kinds(tokenizeLine('# language: en', feature).tokens)).toEqual([['comment', '# language: en']]);
    expect(kinds(tokenizeLine('@REQ-026 @slow', feature).tokens)).toEqual([
      ['tag', '@REQ-026'],
      ['tag', '@slow']
    ]);
    expect(kinds(tokenizeLine('  Scenario Outline: Every hunk', feature).tokens)).toEqual([
      ['keyword', 'Scenario'],
      ['keyword', 'Outline']
    ]);
  });

  it('tokenizeLine_WhenProseUsesAStepWordMidLine_ShouldNotMarkIt', () => {
    expect(kinds(tokenizeLine('But the boiler keeps its minimum. And it never stops.', md).tokens)).toEqual([['keyword', 'But']]);
    expect(kinds(tokenizeLine('- Given a target, Then it is lowered', md).tokens)).toEqual([
      ['tag', '- '],
      ['keyword', 'Given']
    ]);
  });
});

describe('EARS rules and examples in prose (REQ-038 AC8)', () => {
  const md = languageOf('spec.md');

  it('highlightSentence_WhenGivenAnExample_ShouldMarkEachClauseWord', () => {
    expect(kinds(highlightSentence('Given a target of 20 °C, when it is 23:00, then the target is 17 °C'))).toEqual([
      ['keyword', 'Given'],
      ['keyword', 'when'],
      ['keyword', 'then']
    ]);
  });

  it('highlightSentence_WhenGivenEarsRulesWithNames_ShouldMarkTheKeywordsAndShall', () => {
    const tokens = highlightSentence('Night setback: While it is night, the thermostat shall lower the target\nRejects: If the target is 40 °C, then the thermostat shall reject it');

    expect(kinds(tokens)).toEqual([
      ['keyword', 'While'],
      ['keyword', 'shall'],
      ['keyword', 'If'],
      ['keyword', 'then'],
      ['keyword', 'shall']
    ]);
    expect(tokens.map((t) => t.text).join('')).toBe('Night setback: While it is night, the thermostat shall lower the target\nRejects: If the target is 40 °C, then the thermostat shall reject it');
  });

  it('highlightSentence_WhenAClauseWordIsMidSentence_ShouldNotMarkIt', () => {
    expect(kinds(highlightSentence('Marshall asks if the boiler stops at 12:00 then'))).toEqual([]);
  });

  it('highlightSentence_WhenProseIsNeitherARuleNorAnExample_ShouldMarkNothing', () => {
    expect(kinds(highlightSentence('It is night between 22:00 and 05:59, when residents sleep'))).toEqual([]);
    expect(kinds(highlightSentence('Each period has an offset from the base target, and both `TargetFor` and `Describe` read that table.'))).toEqual([]);
    expect(kinds(highlightSentence('Who benefits from this refactoring, and what do they gain?'))).toEqual([]);
    expect(kinds(highlightSentence('If you approve, then I write the spec. When it is late, we stop.'))).toEqual([]);
  });

  it('highlightSentence_WhenGivenAMultiLineExample_ShouldMarkEachStepLineUntilABlankLine', () => {
    expect(kinds(highlightSentence('Given a target of 20 °C\nWhen it is 23:00\nThen the target is 17 °C\nAnd the display says Night'))).toEqual([
      ['keyword', 'Given'],
      ['keyword', 'When'],
      ['keyword', 'Then'],
      ['keyword', 'And']
    ]);
    expect(kinds(highlightSentence('Given a target of 20 °C\nThen it is warm\n\nAnd now something else, and more'))).toEqual([
      ['keyword', 'Given'],
      ['keyword', 'Then']
    ]);
  });

  it('highlightSentence_WhenAnExampleIsAListItem_ShouldMarkIt', () => {
    expect(kinds(highlightSentence('- Given it is Friday, when it is 15:00, then the target is base'))).toEqual([
      ['keyword', 'Given'],
      ['keyword', 'when'],
      ['keyword', 'then']
    ]);
  });

  it('highlightSentence_WhenTextLooksLikeMarkup_ShouldKeepItAsText', () => {
    expect(highlightSentence('<b>When</b> it is late')).toEqual([{ text: '<b>When</b> it is late', kind: 'plain' }]);
  });

  it('tokenizeLine_WhenASpecLineIsAnEarsRule_ShouldMarkItsKeywordAndShall', () => {
    expect(kinds(tokenizeLine('While it is night, the thermostat shall lower the target', md).tokens)).toEqual([
      ['keyword', 'While'],
      ['keyword', 'shall']
    ]);
  });
});

describe('EARS sentences in feature files and specs (REQ-038 AC8)', () => {
  const feature = languageOf('features/acme-101-night.feature');
  const md = languageOf('spec.md');

  it('tokenizeLine_WhenAFeatureFileHasAnEarsLine_ShouldHighlightItAsTheChatDoes', () => {
    const line = '  EARS (state-driven): While it is between 22:00 and 05:59, the thermostat shall use a lower target';
    const { tokens } = tokenizeLine(line, feature);

    expect(kinds(tokens)).toEqual([
      ['keyword', 'EARS'],
      ['comment', ' (state-driven)'],
      ['keyword', 'While'],
      ['keyword', 'shall']
    ]);
    expect(tokens.map((t) => t.text).join('')).toBe(line);
  });

  it('tokenizeLine_WhenAnEarsLineIsComplex_ShouldMarkTheWhenAfterTheComma', () => {
    const { tokens } = tokenizeLine('  EARS (complex): While heating, when a window opens, the thermostat shall pause', feature);

    expect(kinds(tokens).filter(([kind]) => kind === 'keyword').map(([, text]) => text)).toEqual(['EARS', 'While', 'when', 'shall']);
  });

  it('tokenizeLine_WhenASpecLineStatesAnUnwantedBehaviourRule_ShouldMarkThenAfterTheComma', () => {
    const { tokens } = tokenizeLine('- If the sensor fails, then the thermostat shall keep the last target', md);

    expect(kinds(tokens).filter(([kind]) => kind === 'keyword').map(([, text]) => text)).toEqual(['If', 'then', 'shall']);
  });

  it('tokenizeLine_WhenSpecProseHasNoShall_ShouldLeaveThenAfterACommaPlain', () => {
    const { tokens } = tokenizeLine('Yes, then we ship', md);

    expect(kinds(tokens).filter(([kind]) => kind === 'keyword')).toEqual([]);
  });

  it('tokenizeLine_WhenEarsAppearsMidLineInAFeatureFile_ShouldNotTreatItAsTheEarsLine', () => {
    const { tokens } = tokenizeLine('    Given EARS: none', feature);

    expect(kinds(tokens)).toEqual([['keyword', 'Given']]);
  });
});
