<!--
  A run's patch by file (REQ-006 AC12): one fold per file with its path, how it changed and its +/- counts, its
  hunks highlighted as the review board shows them (REQ-026 AC9); the raw patch one fold away. Text only (QUAL-004).
-->
<script lang="ts">
  import { splitPatch } from '#lib/run-report.ts';
  import DiffView from './DiffView.svelte';

  let { patch, id }: { patch: string; id: string } = $props();

  const files = $derived(splitPatch(patch));
  const added = $derived(files.reduce((n, f) => n + f.added, 0));
  const removed = $derived(files.reduce((n, f) => n + f.removed, 0));
  // A small patch opens whole; a large one lists its files folded.
  const openFiles = $derived(files.length <= 3);
  let expanded = $state<boolean | null>(null);
</script>

<div {id} class="patch-view">
  {#if files.length > 0}
    <div class="trajectory-tools">
      <p class="detail">
        {files.length} {files.length === 1 ? 'file' : 'files'} · <span class="added">+{added}</span> <span class="removed">−{removed}</span>
      </p>
      <div class="actions">
        <button class="button quiet" type="button" onclick={() => (expanded = true)}>Expand all</button>
        <button class="button quiet" type="button" onclick={() => (expanded = false)}>Collapse all</button>
      </div>
    </div>
    {#each files as file, f (f)}
      <details class="panel patch-file" open={expanded ?? openFiles}>
        <summary>
          <span class="mono patch-path">{#if file.oldPath}{file.oldPath} → {/if}{file.path}</span>
          {#if file.change !== 'changed'}<span class="patch-change">{file.change}</span>{/if}
          <span class="patch-counts"><span class="added">+{file.added}</span> <span class="removed">−{file.removed}</span></span>
        </summary>
        {#if file.binary}
          <p class="detail patch-note">A binary file; its content is not shown.</p>
        {:else if file.hunks.length === 0}
          <p class="detail patch-note">No line changed.</p>
        {:else}
          {#each file.hunks as hunk, h (h)}
            <DiffView path={file.path} diff={hunk} findings={[]} layout="unified" busy={false} currentFinding={null} ondecide={() => {}} />
          {/each}
        {/if}
      </details>
    {/each}
  {/if}
  <details class="raw-fold" open={files.length === 0}>
    <summary><span class="toggle">Raw patch</span></summary>
    <div class="run-text"><pre>{patch}</pre></div>
  </details>
</div>
