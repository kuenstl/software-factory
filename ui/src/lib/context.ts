// Extra context for the refinement chat (REQ-037): what the user typed or picked, before the API checks it.

/** The most characters a file may hold; the API refuses longer ones (REQ-037 AC5). */
export const MAX_FILE_CHARACTERS = 100_000;

/** A Jira key standing on its own in prose, in upper case: the API takes these from the chat (REQ-037 AC12). */
const MENTIONED_JIRA = /(?<![\w/.#-])[A-Z][A-Z0-9_]*-[1-9][0-9]*(?![\w/-])/g;

/** A GitHub issue as `owner/repo#12` or its address; a bare `#12` is too often something else. */
const MENTIONED_GITHUB = /https:\/\/[^/\s]+\/(?:api\/v3\/repos\/)?[A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+\/(?:issues|pull)\/[0-9]{1,9}\S*|(?<![\w/.-])[A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+#[0-9]{1,9}\b/g;

/** A refinement holds at most this many items of context (REQ-037 AC5). */
export const MAX_CONTEXT_ITEMS = 10;

/** At most this many issues are taken from one text, as in the API. */
export const MAX_MENTIONS = 5;

/**
 * The issues a text names, in order and without repeats, as the API reads them when the text is sent
 * (REQ-037 AC12): shown under the answer box before sending. Whether each exists is the API's to find out.
 */
export function mentions(text: string): string[] {
  const found: { at: number; reference: string }[] = [];
  for (const match of text.matchAll(MENTIONED_GITHUB)) {
    found.push({ at: match.index, reference: match[0].replace(/[.,;:)!?]+$/, '') });
  }

  for (const match of text.matchAll(MENTIONED_JIRA)) {
    if (!found.some((f) => match.index >= f.at && match.index < f.at + f.reference.length)) {
      found.push({ at: match.index, reference: match[0] });
    }
  }

  const seen = new Set<string>();
  return found
    .sort((a, b) => a.at - b.at)
    .map((f) => f.reference)
    .filter((r) => !seen.has(r.toUpperCase()) && seen.add(r.toUpperCase()))
    .slice(0, MAX_MENTIONS);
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

/** A file's size in the answer box, e.g. `820 B`, `12 KB`, `1.4 MB`. */
export function fileSize(bytes: number): string {
  if (bytes < 1024) {
    return `${bytes} B`;
  }

  if (bytes < 1024 * 1024) {
    return `${Math.round(bytes / 1024)} KB`;
  }

  return `${(bytes / (1024 * 1024)).toFixed(1).replace(/\.0$/, '')} MB`;
}
