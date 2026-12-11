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

/** The most bytes a PDF or Word document may have; the API reads its text (REQ-037 AC11, ADR-0046). */
export const MAX_DOCUMENT_BYTES = 10 * 1024 * 1024;

/** Files the API turns into text, and those it refuses with a reason: it says which. */
const DOCUMENT = /\.(pdf|docx|doc|odt|rtf)$/i;

/** What the file picker offers; other files can still be picked through "All files". */
export const CONTEXT_FILE_TYPES = '.pdf,.docx,.md,.txt,.json,.yaml,.yml,.xml,.csv,.feature,text/*';

/** Whether the API reads this file's text (a PDF or a Word document) instead of the browser. */
export function isDocument(name: string): boolean {
  return DOCUMENT.test(name);
}

type ContextFile = Pick<File, 'name' | 'size' | 'text' | 'arrayBuffer'>;

/** A text file's text, a document's bytes in base64, or the reason it cannot be context: not text, or too long. */
export async function readContextFile(file: ContextFile): Promise<{ name: string; content: string } | { name: string; data: string } | { problem: string }> {
  if (isDocument(file.name)) {
    if (file.size > MAX_DOCUMENT_BYTES) {
      return { problem: `${file.name} is larger than 10 MB; add the part that matters.` };
    }

    return { name: file.name, data: base64(new Uint8Array(await file.arrayBuffer())) };
  }

  // UTF-8 takes up to 4 bytes per character; a larger file cannot fit, so it is not read at all.
  if (file.size > MAX_FILE_CHARACTERS * 4) {
    return { problem: `${file.name} is too large; add a text file of at most 100,000 characters.` };
  }

  const content = await file.text();
  if (content.includes('\0')) {
    return { problem: `${file.name} is not a text file; add text, PDF or Word (.docx) files.` };
  }

  if (content.length > MAX_FILE_CHARACTERS) {
    return { problem: `${file.name} has more than 100,000 characters; add the part that matters.` };
  }

  return { name: file.name, content };
}

/** Bytes as base64, in chunks so a large document does not overflow the call stack. */
function base64(bytes: Uint8Array): string {
  let binary = '';
  for (let i = 0; i < bytes.length; i += 0x8000) {
    binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  }

  return btoa(binary);
}

/** The size of an item of context, e.g. `1.2k characters`. */
export function characterCount(characters: number): string {
  if (characters < 1000) {
    return characters === 1 ? '1 character' : `${characters} characters`;
  }

  return `${(characters / 1000).toFixed(1).replace(/\.0$/, '')}k characters`;
}
