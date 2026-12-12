// Syntax highlighting for the diff view (REQ-026 AC9, ADR-0026): a small tokenizer of our own that
// returns plain text pieces with a kind, never HTML, so repository content stays text (QUAL-004).
// It is deliberately approximate: comments, strings, numbers, keywords, type names, keys and tags.
import type { DiffLine } from './diff';
import type { Segment } from './diff';

export type TokenKind = 'plain' | 'keyword' | 'type' | 'string' | 'number' | 'comment' | 'key' | 'tag';

export interface Token {
  text: string;
  kind: TokenKind;
}

/** A piece of a diff line: its syntax kind and whether the word diff marks it changed. */
export interface Piece extends Token {
  changed: boolean;
}

type Family = 'code' | 'yaml' | 'xml' | 'json' | 'markdown';

/** How one language is read. */
export interface Language {
  name: string;
  family: Family;
  lineComments: string[];
  /** Opening and closing of a block comment, if the language has one. */
  block: [string, string] | null;
  keywords: ReadonlySet<string>;
  /** Whether a capitalised identifier is shown as a type name. */
  pascalTypes: boolean;
  /** A line comment starts only at the start of the line or after white space (`#` in shell and YAML). */
  commentAfterSpace?: boolean;
  /** Keywords match in any case (PowerShell). */
  ignoreCase?: boolean;
  /** Backticks quote a string: with escapes (TypeScript template) or raw (Go). */
  backtick?: 'escaped' | 'raw';
  /** A quote right after a letter or digit is text, as in `don't` (shell words, YAML values). */
  quotesOnlyBetweenWords?: boolean;
  /** `@name` is a tag (Gherkin). */
  atTags?: boolean;
  /** Keywords count only as a line's first words, after any list marker (Gherkin and Markdown step words). */
  keywordsAtLineStart?: boolean;
  /** A line `EARS (<pattern>): <sentence>` holds an EARS rule, highlighted as the chat shows it (REQ-038 AC8). */
  earsLines?: boolean;
}

const words = (list: string) => new Set(list.split(/\s+/).filter(Boolean));

const CSHARP = words(`abstract as async await base bool break byte case catch char checked class const continue decimal default
  delegate do double else enum event explicit extern false finally fixed float for foreach get goto if implicit in init int
  interface internal is lock long namespace new null object operator out override params private protected public readonly
  record ref required return sbyte sealed set short sizeof stackalloc static string struct switch this throw true try typeof
  uint ulong unchecked unsafe ushort using var virtual void volatile when where while with yield`);
const TYPESCRIPT = words(`abstract any as async await boolean break case catch class const constructor continue debugger declare
  default delete do else enum export extends false finally for from function get if implements import in infer instanceof
  interface is keyof let module namespace never new null number object of private protected public readonly return satisfies
  set static string super switch symbol this throw true try type typeof undefined unknown var void while with yield`);
const JAVA = words(`abstract assert boolean break byte case catch char class const continue default do double else enum extends
  false final finally float for goto if implements import instanceof int interface long native new null package private
  protected public record return short static super switch synchronized this throw throws transient true try var void volatile while`);
const KOTLIN = words(`as break class continue do else false for fun if in interface is null object package return super this
  throw true try typealias typeof val var when while by catch constructor data enum finally get import init internal lateinit
  open override private protected public sealed set suspend`);
const GO = words(`break case chan const continue default defer else fallthrough for func go goto if import interface map package
  range return select struct switch type var true false nil`);
const PYTHON = words(`and as assert async await break class continue def del elif else except False finally for from global if
  import in is lambda None nonlocal not or pass raise return True try while with yield`);
const SHELL = words(`if then else elif fi case esac for while until do done in function return local export set unset echo exit`);
const POWERSHELL = words(`begin break catch class continue data do dynamicparam else elseif end exit filter finally for foreach
  function if in param process return switch throw trap try until using var while`);
const LITERALS = words('true false null yes no on off');
/** Gherkin step words, as specs write them in Markdown (REQ-002). */
const GHERKIN = words('Feature Rule Background Scenario Outline Example Examples Given When Then And But');

/** In a spec, a line may also start an EARS rule (REQ-038): While, If and Where besides When. */
const SPEC_WORDS = new Set([...GHERKIN, 'While', 'If', 'Where']);

const code = (
  name: string,
  keywords: ReadonlySet<string>,
  pascalTypes = true,
  lineComments = ['//'],
  block: [string, string] | null = ['/*', '*/'],
  extra: Partial<Language> = {}
): Language => ({ name, family: 'code', lineComments, block, keywords, pascalTypes, ...extra });

const LANGUAGES: Record<string, Language> = {
  cs: code('C#', CSHARP),
  ts: code('TypeScript', TYPESCRIPT, true, ['//'], ['/*', '*/'], { backtick: 'escaped' }),
  java: code('Java', JAVA),
  kt: code('Kotlin', KOTLIN),
  go: code('Go', GO, true, ['//'], ['/*', '*/'], { backtick: 'raw' }),
  py: code('Python', PYTHON, true, ['#'], null),
  sh: code('Shell', SHELL, false, ['#'], null, { commentAfterSpace: true, quotesOnlyBetweenWords: true }),
  ps1: code('PowerShell', POWERSHELL, false, ['#'], ['<#', '#>'], { ignoreCase: true }),
  yaml: { name: 'YAML', family: 'yaml', lineComments: ['#'], block: null, keywords: LITERALS, pascalTypes: false, commentAfterSpace: true, quotesOnlyBetweenWords: true },
  xml: { name: 'XML', family: 'xml', lineComments: [], block: ['<!--', '-->'], keywords: new Set(), pascalTypes: false },
  json: { name: 'JSON', family: 'json', lineComments: [], block: null, keywords: LITERALS, pascalTypes: false },
  feature: code('Gherkin', GHERKIN, false, ['#'], null, { commentAfterSpace: true, atTags: true, keywordsAtLineStart: true, earsLines: true }),
  md: { name: 'Markdown', family: 'markdown', lineComments: [], block: null, keywords: SPEC_WORDS, pascalTypes: false, keywordsAtLineStart: true }
};

const EXTENSIONS: Record<string, string> = {
  cs: 'cs', csx: 'cs',
  ts: 'ts', tsx: 'ts', js: 'ts', jsx: 'ts', mjs: 'ts', cjs: 'ts',
  java: 'java', kt: 'kt', kts: 'kt', go: 'go', py: 'py', sh: 'sh', bash: 'sh', ps1: 'ps1', psm1: 'ps1',
  yml: 'yaml', yaml: 'yaml',
  xml: 'xml', csproj: 'xml', props: 'xml', targets: 'xml', runsettings: 'xml', config: 'xml', xaml: 'xml', svg: 'xml', resx: 'xml', nuspec: 'xml',
  json: 'json',
  md: 'md', markdown: 'md', feature: 'feature'
};

/** The language of a file by its extension; `null` when it is not known, and the lines stay plain. */
export function languageOf(path: string): Language | null {
  const name = path.split('/').at(-1) ?? '';
  const dot = name.lastIndexOf('.');
  const extension = dot < 0 ? '' : name.slice(dot + 1).toLowerCase();
  return LANGUAGES[EXTENSIONS[extension]] ?? null;
}

// Info strings of fenced code that are a language's name rather than a file extension.
const FENCE_NAMES: Record<string, string> = {
  csharp: 'cs', 'c#': 'cs', typescript: 'ts', javascript: 'ts', shell: 'sh', zsh: 'sh', console: 'sh', powershell: 'ps1', pwsh: 'ps1',
  kotlin: 'kt', golang: 'go', python: 'py', html: 'xml', gherkin: 'feature'
};

/** The language of a fenced code block by its info string (`cs`, `csharp`, `bash`, …); `null` when it is not known. */
export function languageOfFence(info: string): Language | null {
  const name = info.trim().split(/\s+/)[0]?.toLowerCase() ?? '';
  return name === '' ? null : languageOf(`fence.${FENCE_NAMES[name] ?? name}`);
}

/** What carries over from one line to the next: an open block comment, or an open XML tag. */
export interface LineState {
  inBlock: boolean;
  inTag: boolean;
}

export const START: LineState = { inBlock: false, inTag: false };

const NUMBER = /^(?:0[xX][\da-fA-F_]+|\d[\d_]*(?:\.\d+)?(?:[eE][+-]?\d+)?)[a-zA-Z]*/;
const IDENTIFIER = /^[A-Za-z_$@][\w$]*/;

/**
 * The end of a string starting at `from` (the quote): after the closing quote, or the end of the line.
 * `verbatim`: a doubled quote stands for one (C# `@"…"`, XML). `raw`: no escapes at all (Go backticks).
 */
function stringEnd(text: string, from: number, verbatim: boolean, raw = false): number {
  const quote = text[from];
  let i = from + 1;
  while (i < text.length) {
    if (!verbatim && !raw && text[i] === '\\') {
      i += 2;
    } else if (text[i] === quote) {
      if (verbatim && text[i + 1] === quote) {
        i += 2; // "" inside a C# verbatim string
      } else {
        return i + 1;
      }
    } else {
      i++;
    }
  }

  return text.length;
}

/** Adds a token, joining it to the last one of the same kind. */
function push(tokens: Token[], text: string, kind: TokenKind) {
  if (text.length === 0) return;
  const last = tokens.at(-1);
  if (last && last.kind === kind) {
    last.text += text;
  } else {
    tokens.push({ text, kind });
  }
}

/** Splits one line into tokens; `state` says whether a block comment or tag is still open from the line before. */
export function tokenizeLine(text: string, language: Language | null, state: LineState = START): { tokens: Token[]; state: LineState } {
  if (!language) return { tokens: text.length > 0 ? [{ text, kind: 'plain' }] : [], state };
  const tokens: Token[] = [];
  const ears = language.earsLines && !state.inBlock ? /^(\s*)(EARS)(\s*\([^)]*\))?(:)(.*)$/.exec(text) : null;
  if (ears) {
    push(tokens, ears[1], 'plain');
    push(tokens, ears[2], 'keyword');
    push(tokens, ears[3] ?? '', 'comment');
    push(tokens, ears[4], 'plain');
    for (const token of highlightSentence(ears[5])) push(tokens, token.text, token.kind);
    return { tokens, state };
  }

  let { inBlock, inTag } = state;
  let i = 0;
  const atLineStart = (at: number) => text.slice(0, at).trim().length === 0;
  /** In a spec line that states an EARS rule, a clause word right after a comma or semicolon also counts ("If …, then"). */
  const earsClause = language.family === 'markdown' && /\bshall\b/i.test(text);
  const afterComma = (at: number) => /[,;][ \t]*$/.test(text.slice(0, at));
  /** Whether only white space, a list marker and other keywords come before `at`. */
  const stepPosition = (at: number) =>
    !language.keywordsAtLineStart ||
    text
      .slice(0, at)
      .replace(/^\s*([-*+]|\d+\.)\s/, '')
      .split(/\s+/)
      .every((w) => w.length === 0 || language.keywords.has(w));

  while (i < text.length) {
    const rest = text.slice(i);

    if (inBlock && language.block) {
      const close = text.indexOf(language.block[1], i);
      const end = close < 0 ? text.length : close + language.block[1].length;
      push(tokens, text.slice(i, end), 'comment');
      inBlock = close < 0;
      i = end;
      continue;
    }

    if (language.block && rest.startsWith(language.block[0])) {
      inBlock = true;
      push(tokens, language.block[0], 'comment');
      i += language.block[0].length;
      continue;
    }

    const comment = language.lineComments.find((c) => rest.startsWith(c));
    if (comment && (!language.commentAfterSpace || i === 0 || /\s/.test(text[i - 1]))) {
      push(tokens, rest, 'comment');
      break;
    }

    if (language.family === 'markdown') {
      // Headings and list markers at the start, table rules and cells, `code` spans, **bold** and Gherkin
      // step words; the rest is prose.
      const heading = i === 0 ? /^#{1,6}\s.*$/.exec(text) : null;
      const tableRule = i === 0 ? /^\s*\|[\s|:-]*-[\s|:-]*$/.exec(text) : null;
      const pipe = rest[0] === '|' && /^\s*\|/.test(text) ? ['|'] : null;
      const bullet = atLineStart(i) ? /^([-*+]|\d+\.)\s/.exec(rest) : null;
      const span = /^`[^`]*`/.exec(rest);
      const bold = /^\*\*[^*\s](?:[^*]*[^*\s])?\*\*/.exec(rest);
      const word = /^\w+/.exec(rest);
      const stepWord = (w: string) =>
        (language.keywords.has(w) && stepPosition(i)) || w.toLowerCase() === 'shall' || (earsClause && CLAUSE_WORDS.has(w.toLowerCase()) && afterComma(i));
      const [found, kind]: [string, TokenKind] = heading
        ? [heading[0], 'key']
        : tableRule || pipe
          ? [(tableRule ?? pipe)![0], 'comment']
          : bullet
            ? [bullet[0], 'tag']
            : span
              ? [span[0], 'string']
              : bold
                ? [bold[0], 'key']
                : word
                  ? [word[0], stepWord(word[0]) ? 'keyword' : 'plain']
                  : [text[i], 'plain'];
      push(tokens, found, kind);
      i += found.length;
      continue;
    }

    if (language.family === 'xml') {
      const tag = /^<\/?[\w:.-]+/.exec(rest) ?? (rest.startsWith('<?') ? ['<?'] : null);
      if (!inTag && tag) {
        push(tokens, tag[0], 'tag');
        inTag = true;
        i += tag[0].length;
        continue;
      }

      if (inTag && /^\/?\??>/.test(rest)) {
        const close = /^\/?\??>/.exec(rest)![0];
        push(tokens, close, 'tag');
        inTag = false;
        i += close.length;
        continue;
      }

      if (inTag && /^[\w:.-]+(?=\s*=)/.test(rest)) {
        const name = /^[\w:.-]+/.exec(rest)![0];
        push(tokens, name, 'key');
        i += name.length;
        continue;
      }

      if (inTag && (rest[0] === '"' || rest[0] === "'")) {
        const end = stringEnd(text, i, true);
        push(tokens, text.slice(i, end), 'string');
        i = end;
        continue;
      }

      push(tokens, text[i], 'plain');
      i++;
      continue;
    }

    if (language.family === 'yaml' && atLineStart(i)) {
      const key = /^(-\s+)?([\w./-]+|"[^"]*"|'[^']*')(?=\s*:(\s|$))/.exec(rest);
      if (key) {
        push(tokens, key[1] ?? '', 'plain');
        push(tokens, key[2], 'key');
        i += key[0].length;
        continue;
      }
    }

    const rawString = language.name === 'C#' ? /^\$*"{3,}/.exec(rest) : null;
    if (rawString) {
      // A C# raw string literal: ends at the same run of quotes, or runs to the end of the line.
      const quotes = rawString[0].replace(/\$/g, '');
      const close = text.indexOf(quotes, i + rawString[0].length);
      const end = close < 0 ? text.length : close + quotes.length;
      push(tokens, text.slice(i, end), 'string');
      i = end;
      continue;
    }

    const verbatim = language.name === 'C#' && /^(\$@|@\$|@)"/.test(rest);
    const prefix = language.name === 'C#' ? /^(\$@|@\$|@|\$)(?=")/.exec(rest)?.[0] ?? '' : '';
    const quote = text[i + prefix.length];
    const insideWord = language.quotesOnlyBetweenWords && i > 0 && /\w/.test(text[i - 1]);
    if (!insideWord && (quote === '"' || quote === "'" || (quote === '`' && language.backtick))) {
      const end = stringEnd(text, i + prefix.length, verbatim, quote === '`' && language.backtick === 'raw');
      const value = text.slice(i, end);
      const isKey = language.family === 'json' && /^\s*:/.test(text.slice(end));
      push(tokens, value, isKey ? 'key' : 'string');
      i = end;
      continue;
    }

    const number = (i === 0 || !/[\w$]/.test(text[i - 1])) && NUMBER.exec(rest);
    if (number) {
      push(tokens, number[0], 'number');
      i += number[0].length;
      continue;
    }

    const tag = language.atTags ? /^@[\w-]+/.exec(rest) : null;
    if (tag) {
      push(tokens, tag[0], 'tag');
      i += tag[0].length;
      continue;
    }

    const word = IDENTIFIER.exec(rest);
    if (word) {
      const name = word[0];
      const bare = name.replace(/^[@$]/, '');
      const lookup = language.ignoreCase ? bare.toLowerCase() : bare;
      const kind: TokenKind = (language.keywords.has(lookup) || language.keywords.has(name)) && stepPosition(i)
        ? 'keyword'
        : language.pascalTypes && /^[A-Z][a-z0-9]/.test(bare) && language.family === 'code'
          ? 'type'
          : 'plain';
      push(tokens, name, kind);
      i += name.length;
      continue;
    }

    push(tokens, text[i], 'plain');
    i++;
  }

  return { tokens, state: { inBlock, inTag } };
}

/** A hunk line's tokens as the old file and as the new file read it; they differ only for a context line. */
export interface SidedTokens {
  old: Token[];
  new: Token[];
}

/**
 * Tokens of every line of a hunk. The old file (context and removed lines) and the new file (context and
 * added lines) each carry their own state, so a block comment opened in an added line colours the added
 * and context lines after it on the new side only.
 */
export function highlightLines(lines: DiffLine[], language: Language | null): SidedTokens[] {
  let oldState = START;
  let newState = START;
  return lines.map((line) => {
    const asOld = line.kind === 'added' ? null : tokenizeLine(line.text, language, oldState);
    const asNew = line.kind === 'removed' ? null : tokenizeLine(line.text, language, newState);
    if (asOld) oldState = asOld.state;
    if (asNew) newState = asNew.state;
    const old = (asOld ?? asNew)!.tokens;
    return { old, new: asNew?.tokens ?? old };
  });
}

/** Lays the word diff's changed ranges over the syntax tokens: each piece has one kind and one changed flag. */
export function mergePieces(tokens: Token[], segments: Segment[]): Piece[] {
  const pieces: Piece[] = [];
  let t = 0;
  let tOffset = 0;
  for (const segment of segments) {
    let left = segment.text.length;
    while (left > 0 && t < tokens.length) {
      const token = tokens[t];
      const take = Math.min(left, token.text.length - tOffset);
      const text = token.text.slice(tOffset, tOffset + take);
      const last = pieces.at(-1);
      if (last && last.kind === token.kind && last.changed === segment.changed) {
        last.text += text;
      } else {
        pieces.push({ text, kind: token.kind, changed: segment.changed });
      }
      left -= take;
      tOffset += take;
      if (tOffset === token.text.length) {
        t++;
        tOffset = 0;
      }
    }
  }

  return pieces;
}

/** A line of code with the line number the orchestrator put in front of it (`35: `), if any. */
export interface NumberedLine {
  number: string;
  tokens: Token[];
}

/**
 * Tokens of every line of a plain piece of code, such as a hunk's context; block comments carry over.
 * With `numbered`, a leading `<number>: ` (the orchestrator's context format) is kept apart, so it is
 * not read as code; without it a line such as `06:30 …` in a spec stays whole.
 */
export function highlightText(text: string, language: Language | null, numbered = false): NumberedLine[] {
  let state = START;
  return text.replace(/\r/g, '').split('\n').map((line) => {
    const number = numbered ? (/^\s*\d+: ?/.exec(line)?.[0] ?? '') : '';
    const result = tokenizeLine(line.slice(number.length), language, state);
    state = result.state;
    return { number, tokens: result.tokens };
  });
}

/** Words that start a clause of a Given/When/Then example or of an EARS rule (REQ-038). */
const CLAUSE_WORDS = new Set(['given', 'when', 'then', 'and', 'but', 'while', 'if', 'where']);

/**
 * Tokens of prose that may hold Given/When/Then examples and EARS rules (REQ-038 AC8), as the chat and the
 * Plan page show them. Only a line that is a rule or an example is marked: a rule says "shall", an example
 * starts with "Given" (or "When …, then …"), and the When/Then/And/But lines right after an example line
 * belong to it; a blank line ends it. On such a line a clause word counts at its start (after a list marker or a rule's `name: `),
 * after a comma or a semicolon; "shall" counts anywhere. In ordinary prose ("…, and both read that table")
 * nothing is marked. Text only, never HTML (QUAL-004).
 */
export function highlightSentence(text: string): Token[] {
  const tokens: Token[] = [];
  let inExample = false;
  for (const [n, line] of text.split('\n').entries()) {
    if (n > 0) push(tokens, '\n', 'plain');
    const lead = /^[ \t]*(?:(?:[-*+]|\d+\.)[ \t]+)?(?:[A-Za-z][\w ()-]*:[ \t]+)?/.exec(line)![0];
    const first = /^[A-Za-z]+/.exec(line.slice(lead.length))?.[0].toLowerCase() ?? '';
    const rule = /\bshall\b/i.test(line);
    const example: boolean =
      first === 'given' ||
      (first === 'when' && /[,;][ \t]*then\b/i.test(line)) ||
      (inExample && ['when', 'then', 'and', 'but'].includes(first));
    inExample = example;
    if (!rule && !example) {
      push(tokens, line, 'plain');
      continue;
    }

    const words = /[A-Za-z]+/g;
    let last = 0;
    for (let match = words.exec(line); match; match = words.exec(line)) {
      const word = match[0].toLowerCase();
      const clauseStart = match.index === lead.length || /[,;][ \t]*$/.test(line.slice(0, match.index));
      if (word === 'shall' || (CLAUSE_WORDS.has(word) && clauseStart)) {
        push(tokens, line.slice(last, match.index), 'plain');
        push(tokens, match[0], 'keyword');
        last = match.index + match[0].length;
      }
    }
    push(tokens, line.slice(last), 'plain');
  }
  return tokens;
}
