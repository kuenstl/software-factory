<!-- The end of a run's test output (REQ-006 AC12) with passed lines in green and failed lines in red; text only (QUAL-004). -->
<script lang="ts">
  import { toneLines } from '#lib/run-report.ts';

  let { text, id }: { text: string; id: string } = $props();

  const lines = $derived(toneLines(text));
</script>

<pre class="test-output" {id}>{#each lines as line, i (i)}{#if i > 0}{'\n'}{/if}{#if line.tone === 'plain'}{line.text}{:else}<span class="out-{line.tone}">{line.text}</span>{/if}{/each}</pre>
