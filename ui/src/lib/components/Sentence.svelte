<!-- Prose with Given/When/Then and EARS keywords highlighted (REQ-038 AC8); text only, never HTML (QUAL-004). -->
<script lang="ts">
  import { highlightSentence } from '#lib/syntax.ts';

  let { text }: { text: string } = $props();

  const tokens = $derived(highlightSentence(text));
</script>

<span class="sentence">{#each tokens as token, t (t)}{#if token.kind === 'keyword'}<span class="tok-keyword">{token.text}</span>{:else}{token.text}{/if}{/each}</span>
