<!-- Text the planning agent wrote (REQ-034 AC13): research findings, risk, rollback, out of scope.
     Markdown built as elements from a parsed tree, never inserted as raw HTML (QUAL-004). -->
<script lang="ts">
  import { parseMarkdown } from '#lib/markdown.ts';
  import MarkdownBlocks from '#lib/components/markdown/MarkdownBlocks.svelte';

  let { text, id }: { text: string; id?: string } = $props();

  const blocks = $derived(parseMarkdown(text));
</script>

<div class="plan-text markdown-body" {id}><MarkdownBlocks {blocks} /></div>
