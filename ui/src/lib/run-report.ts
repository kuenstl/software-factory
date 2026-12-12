// A run's patch and test output as its page shows them (REQ-006 AC12): the patch split into files and hunks,
// the test output's lines marked passed or failed. Plain strings only; the page renders them as text (QUAL-004).

export type FileChange = 'added' | 'deleted' | 'renamed' | 'changed';

/** One file of a unified git patch: its path, how it changed, its line counts and its hunks (each from its `@@`). */
export interface PatchFile {
  path: string;
  /** The path before a rename, otherwise `null`. */
  oldPath: string | null;
  change: FileChange;
  added: number;
  removed: number;
  binary: boolean;
  hunks: string[];
}

const DIFF_GIT = /^diff --git a\/(.+?) b\/(.+)$/;

/** Splits a `git diff` patch into its files. Text before the first `diff --git` is ignored. */
export function splitPatch(patch: string): PatchFile[] {
  const files: PatchFile[] = [];
  let file: PatchFile | null = null;
  let hunk: string[] | null = null;

  const closeHunk = () => {
    if (file && hunk) file.hunks.push(hunk.join('\n'));
    hunk = null;
  };

  for (const line of patch.replace(/\r/g, '').split('\n')) {
    const head = DIFF_GIT.exec(line);
    if (head) {
      closeHunk();
      file = { path: head[2], oldPath: null, change: 'changed', added: 0, removed: 0, binary: false, hunks: [] };
      files.push(file);
      continue;
    }

    if (!file) continue;

    if (line.startsWith('@@')) {
      closeHunk();
      hunk = [line];
      continue;
    }

    if (hunk) {
      if (line.startsWith('+')) file.added++;
      else if (line.startsWith('-')) file.removed++;
      hunk.push(line);
      continue;
    }

    // The file's header lines, before its first hunk.
    if (line.startsWith('new file mode')) file.change = 'added';
    else if (line.startsWith('deleted file mode')) file.change = 'deleted';
    else if (line.startsWith('rename from ')) {
      file.change = 'renamed';
      file.oldPath = line.slice('rename from '.length);
    } else if (line.startsWith('rename to ')) file.path = line.slice('rename to '.length);
    else if (line.startsWith('Binary files ') || line === 'GIT binary patch') file.binary = true;
  }

  closeHunk();
  return files;
}

export type OutputTone = 'plain' | 'passed' | 'failed';

/** One line of test output and whether it reports a pass or a failure. */
export interface OutputLine {
  text: string;
  tone: OutputTone;
}

const FAILED = /\b(failed|failure|error)\b|^\s*(✗|×|X )|\[FAIL\]/i;
const PASSED = /\bpassed\b|^\s*✓|\[PASS\]|\bsucceeded\b/i;
/** A tally such as "Failed: 0" or "0 errors" reports nothing failed: it is removed before looking for failures. */
const NOTHING_FAILED = /\b(failed|errors?):\s*0\b|\b0\s+(failed|errors?)\b/gi;

/** Marks each line of test output as passed, failed or plain, so a reader finds the failures at a glance. */
export function toneLines(output: string): OutputLine[] {
  return output.replace(/\r/g, '').split('\n').map((text) => {
    const rest = text.replace(NOTHING_FAILED, '');
    const tone: OutputTone = FAILED.test(rest) ? 'failed' : PASSED.test(text) || rest !== text ? 'passed' : 'plain';
    return { text, tone };
  });
}
