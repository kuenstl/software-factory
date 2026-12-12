import { describe, expect, it } from 'vitest';
import { splitPatch, toneLines } from './run-report';

const PATCH = `diff --git a/src/A.cs b/src/A.cs
index 1..2 100644
--- a/src/A.cs
+++ b/src/A.cs
@@ -1,3 +1,3 @@ class A
 one
-two
+deux
@@ -10,2 +10,3 @@
 ten
+eleven
diff --git a/tests/New.cs b/tests/New.cs
new file mode 100644
--- /dev/null
+++ b/tests/New.cs
@@ -0,0 +1 @@
+new
diff --git a/old.txt b/new.txt
similarity index 100%
rename from old.txt
rename to new.txt
diff --git a/logo.png b/logo.png
Binary files a/logo.png and b/logo.png differ`;

describe('run report', () => {
  it('splitPatch_WhenThePatchHasSeveralFiles_ShouldSplitFilesAndHunksWithTheirCounts', () => {
    const files = splitPatch(PATCH);
    expect(files.map((f) => [f.path, f.change, f.added, f.removed, f.hunks.length])).toEqual([
      ['src/A.cs', 'changed', 2, 1, 2],
      ['tests/New.cs', 'added', 1, 0, 1],
      ['new.txt', 'renamed', 0, 0, 0],
      ['logo.png', 'changed', 0, 0, 0]
    ]);
    expect(files[0].hunks[0]).toBe('@@ -1,3 +1,3 @@ class A\n one\n-two\n+deux');
    expect(files[2].oldPath).toBe('old.txt');
    expect(files[3].binary).toBe(true);
  });

  it('splitPatch_WhenTheTextIsNoGitPatch_ShouldFindNoFile', () => {
    expect(splitPatch('just text')).toEqual([]);
  });

  it('toneLines_WhenLinesReportPassesAndFailures_ShouldMarkThem', () => {
    const tones = toneLines('Build started\n  Failed Acme.Tests.A [12 ms]\nPassed!  - Failed: 0, Passed: 32\nFailed!  - Failed: 1, Passed: 31, Errors: 0\nerror CS1002: ; expected').map((l) => l.tone);
    expect(tones).toEqual(['plain', 'failed', 'passed', 'failed', 'failed']);
  });
});
