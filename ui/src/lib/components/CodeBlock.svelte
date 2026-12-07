<!-- A piece of repository code, syntax highlighted by its file's extension (REQ-021 AC9); text only (QUAL-004). -->
<script lang="ts">
  import { highlightText, languageOf } from '#lib/syntax.ts';

  let { path, text }: { path: string; text: string } = $props();

  const lines = $derived(highlightText(text, languageOf(path)));
</script>

<pre class="code-block">{#each lines as tokens, i (i)}{#if i > 0}{'\n'}{/if}{#each tokens as token, t (t)}{#if token.kind === 'plain'}{token.text}{:else}<span class="tok-{token.kind}">{token.text}</span>{/if}{/each}{/each}</pre>
