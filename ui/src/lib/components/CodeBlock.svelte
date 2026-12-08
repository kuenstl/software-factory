<!-- A piece of repository code, syntax highlighted by its file's extension (REQ-026 AC9); text only (QUAL-004). -->
<script lang="ts">
  import { highlightText, languageOf } from '#lib/syntax.ts';

  let { path, text, numbered = false }: { path: string; text: string; /** Lines start with `<number>: `, as the hunk's context does. */ numbered?: boolean } = $props();

  const lines = $derived(highlightText(text, languageOf(path), numbered));
</script>

<pre class="code-block">{#each lines as line, i (i)}{#if i > 0}{'\n'}{/if}{#if line.number}<span class="ln">{line.number}</span>{/if}{#each line.tokens as token, t (t)}{#if token.kind === 'plain'}{token.text}{:else}<span class="tok-{token.kind}">{token.text}</span>{/if}{/each}{/each}</pre>
