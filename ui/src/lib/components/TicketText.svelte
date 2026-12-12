<!-- A ticket's description (REQ-039 AC11): a GitHub issue's Markdown body rendered as headings, lists, tables
     and so on, built as elements from a parsed tree, never inserted as raw HTML (QUAL-004); a Jira description as plain text. -->
<script lang="ts">
  import { parseMarkdown } from '#lib/markdown.ts';
  import MarkdownBlocks from '#lib/components/markdown/MarkdownBlocks.svelte';

  let { text, markdown }: { text: string; /** The text is Markdown (a GitHub issue body). */ markdown: boolean } = $props();

  const blocks = $derived(markdown ? parseMarkdown(text) : []);
</script>

{#if markdown}
  <div class="ticket-text markdown-body"><MarkdownBlocks {blocks} /></div>
{:else}
  <p class="ticket-text">{text}</p>
{/if}
