<!-- Inline spans of a Markdown block (REQ-039 AC11). Text only: every span is an element with text content,
     never inserted as raw HTML (QUAL-004). Links show their text, with the address as a tooltip; the factory opens none. -->
<script lang="ts">
  import type { Inline } from '#lib/markdown.ts';
  import MarkdownInline from '#lib/components/markdown/MarkdownInline.svelte';

  let { inlines }: { inlines: Inline[] } = $props();
</script>

{#each inlines as node, i (i)}{#if node.kind === 'text'}{node.text}{:else if node.kind === 'code'}<code>{node.text}</code>{:else if node.kind === 'strong'}<strong><MarkdownInline inlines={node.children} /></strong>{:else if node.kind === 'em'}<em><MarkdownInline inlines={node.children} /></em>{:else if node.kind === 'del'}<del><MarkdownInline inlines={node.children} /></del>{:else if node.kind === 'link'}<span class="md-link" title={node.url}><MarkdownInline inlines={node.children} /></span>{:else if node.kind === 'break'}<br />{/if}{/each}
