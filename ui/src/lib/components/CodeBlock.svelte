<!-- A piece of repository code, syntax highlighted by its file's extension (REQ-026 AC9); text only (QUAL-004). -->
<script lang="ts">
  import { highlightText, languageOf, type Language } from '#lib/syntax.ts';

  let {
    path = '',
    language,
    text,
    numbered = false
  }: {
    path?: string;
    /** The language when no path names it, e.g. a fenced code block's; otherwise it comes from the path's extension. */
    language?: Language | null;
    text: string;
    /** Lines start with `<number>: `, as the hunk's context does. */ numbered?: boolean;
  } = $props();

  const lines = $derived(highlightText(text, language === undefined ? languageOf(path) : language, numbered));
</script>

<pre class="code-block">{#each lines as line, i (i)}{#if i > 0}{'\n'}{/if}{#if line.number}<span class="ln">{line.number}</span>{/if}{#each line.tokens as token, t (t)}{#if token.kind === 'plain'}{token.text}{:else}<span class="tok-{token.kind}">{token.text}</span>{/if}{/each}{/each}</pre>
