<!--
  An issue's key, linked to its page in Jira or on GitHub when the backend knows one (REQ-002 AC28,
  ADR-0080). Demo mode has none, so the key stays plain text. The page opens beside the factory: in a
  new tab, or in the system's browser inside the desktop app.
-->
<script lang="ts">
  let { key, url, tracker }: { key: string; url: string | null | undefined; tracker: string } = $props();
</script>

{#if url}
  <a class="mono issue-key" href={url} target="_blank" rel="noopener noreferrer" title="Open {key} in {tracker}">{key}<span class="sr-only"> in {tracker} (opens outside the factory)</span></a>
{:else}
  <span class="mono">{key}</span>
{/if}
