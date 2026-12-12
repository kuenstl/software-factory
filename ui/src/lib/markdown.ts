// A small Markdown reader for ticket descriptions (REQ-039 AC11). It turns a GitHub issue body into a tree of
// blocks and inline spans that Svelte renders as elements; it never produces an HTML string, so ticket text
// can never become markup (QUAL-004). It covers what issue bodies use: headings, paragraphs, lists, tables,
// fenced code, quotes, rules, `code`, **bold**, *emphasis*, ~~strike~~ and links (shown as their text).

/** A run of text inside a block. */
export type Inline =
  | { kind: 'text'; text: string }
  | { kind: 'code'; text: string }
  | { kind: 'strong'; children: Inline[] }
  | { kind: 'em'; children: Inline[] }
  | { kind: 'del'; children: Inline[] }
  | { kind: 'link'; url: string; children: Inline[] }
  | { kind: 'break' };

/** One list item: its own text and any blocks nested below it. */
export interface ListItem {
  inlines: Inline[];
  /** `true` or `false` for a task list item (`- [x]`), otherwise `null`. */
  checked: boolean | null;
  children: Block[];
}

export type Align = 'left' | 'center' | 'right' | null;

/** A block of a Markdown document. */
export type Block =
  | { kind: 'heading'; level: number; inlines: Inline[] }
  | { kind: 'paragraph'; inlines: Inline[] }
  | { kind: 'code'; language: string; text: string }
  | { kind: 'rule' }
  | { kind: 'quote'; children: Block[] }
  | { kind: 'list'; ordered: boolean; start: number; items: ListItem[] }
  | { kind: 'table'; align: Align[]; header: Inline[][]; rows: Inline[][][] };

const HEADING = /^ {0,3}(#{1,6})(?:\s+(.*?))?(?:\s+#+)?\s*$/;
const FENCE = /^ {0,3}(`{3,}|~{3,})\s*([^`\s]*)/;
const RULE = /^ {0,3}([-*_])(?:\s*\1){2,}\s*$/;
const QUOTE = /^ {0,3}>\s?/;
const LIST_ITEM = /^( *)([-*+]|\d{1,9}[.)])(\s+|$)/;
const TABLE_RULE = /^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$/;

/** Reads a Markdown document into blocks. Line endings may be `\n` or `\r\n`. */
export function parseMarkdown(source: string): Block[] {
  return parseBlocks(source.replace(/\r\n?/g, '\n').replace(/\t/g, '    ').split('\n'));
}

function parseBlocks(lines: string[]): Block[] {
  const blocks: Block[] = [];
  let i = 0;
  while (i < lines.length) {
    const line = lines[i];
    if (line.trim() === '') {
      i++;
      continue;
    }

    const fence = FENCE.exec(line);
    if (fence) {
      const marker = fence[1];
      const body: string[] = [];
      i++;
      while (i < lines.length && !new RegExp(`^ {0,3}${marker[0]}{${marker.length},}\\s*$`).test(lines[i])) body.push(lines[i++]);
      i++; // the closing fence, if any
      blocks.push({ kind: 'code', language: fence[2], text: body.join('\n') });
      continue;
    }

    const heading = HEADING.exec(line);
    if (heading) {
      blocks.push({ kind: 'heading', level: heading[1].length, inlines: parseInline(heading[2] ?? '') });
      i++;
      continue;
    }

    if (RULE.test(line)) {
      blocks.push({ kind: 'rule' });
      i++;
      continue;
    }

    if (QUOTE.test(line)) {
      const body: string[] = [];
      while (i < lines.length && lines[i].trim() !== '' && (QUOTE.test(lines[i]) || body.length > 0)) body.push(lines[i++].replace(QUOTE, ''));
      blocks.push({ kind: 'quote', children: parseBlocks(body) });
      continue;
    }

    if (isTableStart(lines, i)) {
      const align = cells(lines[i + 1]).map(alignOf);
      const header = cells(line).map(parseInline);
      i += 2;
      const rows: Inline[][][] = [];
      while (i < lines.length && lines[i].trim() !== '' && lines[i].includes('|')) {
        const row = cells(lines[i++]).map(parseInline);
        rows.push(align.map((_, c) => row[c] ?? []));
      }
      blocks.push({ kind: 'table', align, header: align.map((_, c) => header[c] ?? []), rows });
      continue;
    }

    if (LIST_ITEM.test(line)) {
      const [list, next] = parseList(lines, i);
      blocks.push(list);
      i = next;
      continue;
    }

    const text: string[] = [];
    while (i < lines.length && lines[i].trim() !== '' && (text.length === 0 || !startsBlock(lines, i))) text.push(lines[i++].trim());
    blocks.push({ kind: 'paragraph', inlines: joinLines(text) });
  }
  return blocks;
}

/** Whether the line interrupts a paragraph. */
function startsBlock(lines: string[], i: number): boolean {
  const line = lines[i];
  return HEADING.test(line) || FENCE.test(line) || RULE.test(line) || QUOTE.test(line) || LIST_ITEM.test(line) || isTableStart(lines, i);
}

function isTableStart(lines: string[], i: number): boolean {
  return i + 1 < lines.length && lines[i].includes('|') && lines[i + 1].includes('-') && TABLE_RULE.test(lines[i + 1]) && lines[i + 1].includes('|');
}

/** A table row's cells; outer pipes are optional and `\|` stays in the cell. */
function cells(row: string): string[] {
  let text = row.trim();
  if (text.startsWith('|')) text = text.slice(1);
  if (text.endsWith('|') && !text.endsWith('\\|')) text = text.slice(0, -1);
  return text.split(/(?<!\\)\|/).map((cell) => cell.trim().replace(/\\\|/g, '|'));
}

function alignOf(rule: string): Align {
  const left = rule.startsWith(':');
  const right = rule.endsWith(':');
  return left && right ? 'center' : right ? 'right' : left ? 'left' : null;
}

/** Reads a list starting at line `start`; returns it and the index of the first line after it. */
function parseList(lines: string[], start: number): [Block, number] {
  const first = LIST_ITEM.exec(lines[start])!;
  const indent = first[1].length;
  const ordered = /\d/.test(first[2]);
  const items: ListItem[] = [];
  let i = start;
  while (i < lines.length) {
    const match = LIST_ITEM.exec(lines[i]);
    if (!match || match[1].length !== indent || /\d/.test(match[2]) !== ordered) break;
    const contentIndent = indent + match[2].length + Math.max(1, Math.min(match[3].length, 4));
    const body: string[] = [lines[i].slice(match[0].length)];
    i++;
    while (i < lines.length) {
      const line = lines[i];
      if (line.trim() === '') {
        // A blank line ends the item unless the next line is indented under it.
        if (i + 1 < lines.length && leading(lines[i + 1]) >= contentIndent) {
          body.push('');
          i++;
          continue;
        }
        break;
      }
      const sibling = LIST_ITEM.exec(line);
      if (sibling && sibling[1].length <= indent) break;
      if (leading(line) < contentIndent && !sibling && startsBlock(lines, i)) break;
      body.push(leading(line) >= contentIndent ? line.slice(contentIndent) : line.trim());
      i++;
    }
    items.push(listItem(body));
    // Blank lines between items of the same list.
    let j = i;
    while (j < lines.length && lines[j].trim() === '') j++;
    const again = j < lines.length ? LIST_ITEM.exec(lines[j]) : null;
    if (j > i && again && again[1].length === indent && /\d/.test(again[2]) === ordered) i = j;
  }
  return [{ kind: 'list', ordered, start: ordered ? parseInt(first[2], 10) : 1, items }, i];
}

function listItem(body: string[]): ListItem {
  let checked: boolean | null = null;
  const task = /^\[([ xX])\]\s+/.exec(body[0]);
  if (task) {
    checked = task[1] !== ' ';
    body[0] = body[0].slice(task[0].length);
  }
  // The item's own text runs up to the first nested block.
  let end = 1;
  while (end < body.length && body[end].trim() !== '' && !startsBlock(body, end)) end++;
  return { inlines: joinLines(body.slice(0, end).map((l) => l.trim())), checked, children: parseBlocks(body.slice(end)) };
}

function leading(line: string): number {
  return line.length - line.trimStart().length;
}

/** Joins a paragraph's lines; GitHub shows a line break in an issue body as a break. */
function joinLines(lines: string[]): Inline[] {
  const result: Inline[] = [];
  lines.forEach((line, n) => {
    if (n > 0) result.push({ kind: 'break' });
    result.push(...parseInline(line));
  });
  return result;
}

const ESCAPABLE = /^\\([\\`*_{}[\]()#+\-.!|~<>])/;

/** Reads the inline spans of one line or cell. */
export function parseInline(text: string): Inline[] {
  const result: Inline[] = [];
  let plain = '';
  const flush = () => {
    if (plain) result.push({ kind: 'text', text: plain });
    plain = '';
  };
  let i = 0;
  while (i < text.length) {
    const rest = text.slice(i);

    const escaped = ESCAPABLE.exec(rest);
    if (escaped) {
      plain += escaped[1];
      i += 2;
      continue;
    }

    const code = /^(`+)([\s\S]*?[^`])\1(?!`)/.exec(rest);
    if (code) {
      flush();
      const inner = code[2];
      result.push({ kind: 'code', text: inner.length > 2 && inner.startsWith(' ') && inner.endsWith(' ') ? inner.slice(1, -1) : inner });
      i += code[0].length;
      continue;
    }

    const link = /^\[([^\]]*)\]\(\s*<?([^)\s>]*)>?(?:\s+"[^"]*")?\s*\)/.exec(rest);
    if (link) {
      flush();
      result.push({ kind: 'link', url: link[2], children: parseInline(link[1]) });
      i += link[0].length;
      continue;
    }

    const auto = /^<(https?:\/\/[^\s>]+)>/.exec(rest);
    if (auto) {
      flush();
      result.push({ kind: 'link', url: auto[1], children: [{ kind: 'text', text: auto[1] }] });
      i += auto[0].length;
      continue;
    }

    const emphasis = delimited(rest, i === 0 ? '' : text[i - 1]);
    if (emphasis) {
      flush();
      result.push(emphasis.node);
      i += emphasis.length;
      continue;
    }

    plain += text[i];
    i++;
  }
  flush();
  return result;
}

/** `**strong**`, `__strong__`, `*em*`, `_em_` or `~~del~~` at the start of `rest`, if it closes. */
function delimited(rest: string, before: string): { node: Inline; length: number } | null {
  for (const [marker, kind] of [
    ['**', 'strong'],
    ['__', 'strong'],
    ['~~', 'del'],
    ['*', 'em'],
    ['_', 'em']
  ] as const) {
    if (!rest.startsWith(marker)) continue;
    const after = rest[marker.length];
    if (after === undefined || /\s/.test(after)) continue;
    // Underscores inside a word (snake_case) are not emphasis.
    if (marker[0] === '_' && /\w/.test(before)) continue;
    let close = rest.indexOf(marker, marker.length + 1);
    while (close !== -1) {
      const inside = rest.slice(marker.length, close);
      const next = rest[close + marker.length];
      const doubled = marker.length === 1 && next === marker;
      const wordAfter = marker[0] === '_' && next !== undefined && /\w/.test(next);
      if (!/\s$/.test(inside) && !doubled && !wordAfter && !/^`[^`]*$/.test(inside)) {
        return { node: { kind, children: parseInline(inside) }, length: close + marker.length };
      }
      close = rest.indexOf(marker, close + (doubled ? 2 : 1));
    }
  }
  return null;
}

/** Plain text of inline spans, for titles and tests. */
export function inlineText(inlines: Inline[]): string {
  return inlines.map((n) => (n.kind === 'text' || n.kind === 'code' ? n.text : n.kind === 'break' ? '\n' : inlineText(n.children))).join('');
}
