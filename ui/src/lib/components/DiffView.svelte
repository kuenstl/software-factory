<!--
  One hunk as a diff (REQ-026 AC1-AC3, ADR-0024): line numbers, +/- markers, word highlights,
  unified or side by side, kept findings below the line they name. Every piece of the diff is
  repository content and rendered as text only (QUAL-004).
-->
<script lang="ts">
  import { lineNumber, marker, parseHunk, placeFindings, replacements, splitRows, wordDiff } from '#lib/diff.ts';
  import type { Layout } from '#lib/review-marks.ts';
  import { highlightLines, languageOf, mergePieces } from '#lib/syntax.ts';
  import type { Finding } from '#lib/types.ts';
  import FindingRow from './FindingRow.svelte';

  let {
    path,
    diff,
    findings,
    layout,
    busy,
    currentFinding,
    ondecide
  }: {
    /** The file's path: its extension picks the syntax highlighting (REQ-026 AC9). */
    path: string;
    diff: string;
    findings: Finding[];
    layout: Layout;
    busy: boolean;
    currentFinding: number | null;
    ondecide: (finding: Finding, accept: boolean) => void;
  } = $props();

  const parsed = $derived(parseHunk(diff));
  const lines = $derived(parsed.lines);
  const placed = $derived(placeFindings(lines, findings));
  const rows = $derived(splitRows(lines));

  /**
   * Each line's text in pieces with their syntax kind, as the old and as the new file read it; a replaced
   * line has its changed words marked. Unified context lines and the right half show the new side.
   */
  const pieces = $derived.by(() => {
    const pairs = replacements(lines);
    const tokens = highlightLines(lines, languageOf(path));
    return lines.map((line, i) => {
      const other = pairs.get(i);
      const words =
        other === undefined
          ? [{ text: line.text, changed: false }]
          : line.kind === 'removed'
            ? wordDiff(line.text, lines[other].text).before
            : wordDiff(lines[other].text, line.text).after;
      return { old: mergePieces(tokens[i].old, words), new: mergePieces(tokens[i].new, words) };
    });
  });
</script>

{#snippet code(index: number, side: 'old' | 'new')}
  <code class="code">{#each pieces[index][side] as piece, p (p)}{#if piece.changed}<mark class="tok-{piece.kind}">{piece.text}</mark>{:else if piece.kind === 'plain'}{piece.text}{:else}<span class="tok-{piece.kind}">{piece.text}</span>{/if}{/each}</code>
{/snippet}

{#snippet findingsBelow(index: number | null)}
  {@const below = index === null ? undefined : placed.below.get(index)}
  {#if below}
    <ul class="findings diff-findings">
      {#each below as finding (finding.id)}
        <FindingRow {finding} {busy} {ondecide} current={finding.id === currentFinding} />
      {/each}
    </ul>
  {/if}
{/snippet}

{#if placed.unplaced.length > 0}
  <ul class="findings">
    {#each placed.unplaced as finding (finding.id)}
      <FindingRow {finding} {busy} {ondecide} showLine current={finding.id === currentFinding} />
    {/each}
  </ul>
{/if}

{#if lines.length === 0 && diff.trim().length > 0}
  <!-- A hunk without a readable @@ header: show it as it came, so the code behind its findings stays visible. -->
  <pre class="diff-raw">{diff}</pre>
{:else}
<div class="diff {layout}">
  {#if parsed.header.length > 0}
    <div class="diff-header mono"><span>@@ -{parsed.oldStart} +{parsed.newStart} @@ {parsed.header}</span></div>
  {/if}
  {#if layout === 'unified'}
    {#each lines as line, i (i)}
      <div class="diff-line {line.kind}">
        <span class="ln">{lineNumber(line.oldLine)}</span>
        <span class="ln">{lineNumber(line.newLine)}</span>
        <span class="mark">{marker(line.kind)}</span>
        <span>{@render code(i, line.kind === 'removed' ? 'old' : 'new')}</span>
      </div>
      {@render findingsBelow(i)}
    {/each}
  {:else}
    {#each rows as row, r (r)}
      <div class="diff-row">
        {#each [row.left, row.right] as index, side (side)}
          {@const line = index === null ? null : lines[index]}
          <div class="diff-half {line?.kind ?? 'blank'}">
            <span class="ln">{line === null ? '' : lineNumber(side === 0 ? line.oldLine : line.newLine)}</span>
            <span class="mark">{line === null ? '' : marker(line.kind)}</span>
            {#if index !== null}{@render code(index, side === 0 ? 'old' : 'new')}{/if}
          </div>
        {/each}
      </div>
      {@render findingsBelow(row.right)}
    {/each}
  {/if}
</div>
{/if}
