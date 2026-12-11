<!-- A ticket's description (REQ-039 AC11): a GitHub issue's Markdown body highlighted as Markdown, a Jira
     description as plain text; text only, never HTML (QUAL-004). -->
<script lang="ts">
  import { highlightText, languageOf } from '#lib/syntax.ts';

  let { text, markdown }: { text: string; /** The text is Markdown (a GitHub issue body). */ markdown: boolean } = $props();

  const lines = $derived(highlightText(text, markdown ? languageOf('issue.md') : null));
</script>

<p class="ticket-text" class:markdown>{#each lines as line, i (i)}{#if i > 0}{'\n'}{/if}{#each line.tokens as token, t (t)}{#if token.kind === 'plain'}{token.text}{:else}<span class="tok-{token.kind}">{token.text}</span>{/if}{/each}{/each}</p>
