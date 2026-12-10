import { describe, expect, it } from 'vitest';
import { characterCount, issueKindOf, readContextFile } from './context.ts';

describe('issueKindOf', () => {
  it.each([
    ['ACME-103', 'JiraIssue'],
    [' acme-7 ', 'JiraIssue'],
    ['acme/thermostat-app#12', 'GitHubIssue'],
    ['#12', 'GitHubIssue'],
    ['https://github.com/acme/app/issues/12', 'GitHubIssue'],
    ['https://github.com/acme/app/pull/3#discussion', 'GitHubIssue'],
    ['night mode', null],
    ['ACME-0', null],
    ['', null]
  ])('reads %s as %s', (reference, kind) => {
    expect(issueKindOf(reference)).toBe(kind);
  });
});

describe('readContextFile', () => {
  const file = (name: string, content: string, size = content.length) => ({ name, size, text: async () => content });

  it('reads a text file', async () => {
    expect(await readContextFile(file('notes.md', '# Notes'))).toEqual({ name: 'notes.md', content: '# Notes' });
  });

  it('refuses a binary file', async () => {
    expect(await readContextFile(file('logo.png', 'PNG\0'))).toEqual({ problem: expect.stringContaining('not a text file') });
  });

  it('refuses a long file without reading a huge one', async () => {
    expect(await readContextFile(file('big.md', 'x'.repeat(100_001)))).toEqual({ problem: expect.stringContaining('more than 100,000') });
    expect(await readContextFile(file('huge.log', '', 1_000_000))).toEqual({ problem: expect.stringContaining('too large') });
  });
});

describe('characterCount', () => {
  it.each([
    [1, '1 character'],
    [999, '999 characters'],
    [1000, '1k characters'],
    [1234, '1.2k characters']
  ])('writes %i as %s', (n, text) => {
    expect(characterCount(n)).toBe(text);
  });
});
