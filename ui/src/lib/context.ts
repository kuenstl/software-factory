// Extra context for the refinement chat (REQ-037): what the user typed or picked, before the API checks it.

import type { ContextKind } from './types.ts';

/** The most characters a file may hold; the API refuses longer ones (REQ-037 AC5). */
export const MAX_FILE_CHARACTERS = 100_000;

/** A Jira key, in any case: the API reads it in upper case. */
const JIRA_KEY = /^[A-Za-z][A-Za-z0-9_]*-[1-9][0-9]*$/;

/** `owner/repo#123`, `#123` or an issue or pull request address. */
const GITHUB_ISSUE = /^(?:(?:[A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+)?#[0-9]+|https:\/\/\S+\/(?:issues|pull)\/[0-9]+\S*)$/;

/** Which kind of issue a reference names, or `null` when it is neither a Jira key nor a GitHub issue. */
export function issueKindOf(reference: string): Exclude<ContextKind, 'File'> | null {
  const text = reference.trim();
  if (JIRA_KEY.test(text)) {
    return 'JiraIssue';
  }

  return GITHUB_ISSUE.test(text) ? 'GitHubIssue' : null;
}

/** A file's text, or the reason it cannot be context: not text, or too long. */
export async function readContextFile(file: Pick<File, 'name' | 'size' | 'text'>): Promise<{ name: string; content: string } | { problem: string }> {
  // UTF-8 takes up to 4 bytes per character; a larger file cannot fit, so it is not read at all.
  if (file.size > MAX_FILE_CHARACTERS * 4) {
    return { problem: `${file.name} is too large; add a text file of at most 100,000 characters.` };
  }

  const content = await file.text();
  if (content.includes('\0')) {
    return { problem: `${file.name} is not a text file; add text files only (Markdown, plain text, code).` };
  }

  if (content.length > MAX_FILE_CHARACTERS) {
    return { problem: `${file.name} has more than 100,000 characters; add the part that matters.` };
  }

  return { name: file.name, content };
}

/** The size of an item of context, e.g. `1.2k characters`. */
export function characterCount(characters: number): string {
  if (characters < 1000) {
    return characters === 1 ? '1 character' : `${characters} characters`;
  }

  return `${(characters / 1000).toFixed(1).replace(/\.0$/, '')}k characters`;
}
