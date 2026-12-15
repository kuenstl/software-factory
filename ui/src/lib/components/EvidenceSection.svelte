<script lang="ts">
  import { ApiError, get, getFile } from '#lib/api.ts';
  import Icon from '#lib/components/Icon.svelte';
  import { checkText, evidenceFileName, fileSize, missingFiles, noBundleText } from '#lib/evidence.ts';
  import type { Evidence, EvidenceCheck } from '#lib/types.ts';

  // A run's evidence bundle (REQ-j3p3 AC6, AC7, AC11): its hash, the download and the check that nothing in it changed.
  let { runId, evidence }: { runId: number; evidence: Evidence } = $props();

  const missing = $derived(missingFiles(evidence));
  const instead = $derived(noBundleText(evidence));

  let check = $state<EvidenceCheck | null>(null);
  let checking = $state(false);
  let downloading = $state(false);
  let problem = $state<string | null>(null);

  async function runCheck() {
    checking = true;
    problem = null;
    try {
      check = await get<EvidenceCheck>(`/runs/${runId}/evidence/check`);
    } catch (e) {
      problem = e instanceof ApiError ? e.message : 'The factory cannot be reached. Is the backend running?';
    }

    checking = false;
  }

  // The check runs when the page opens (AC7), and again on "Check again".
  $effect(() => {
    if (evidence.state === 'Written') {
      void runCheck();
    }
  });

  async function download() {
    downloading = true;
    problem = null;
    try {
      const file = await getFile(`/runs/${runId}/evidence`);
      const url = URL.createObjectURL(file);
      const link = document.createElement('a');
      link.href = url;
      link.download = evidenceFileName(runId);
      link.click();
      URL.revokeObjectURL(url);
    } catch (e) {
      problem = e instanceof ApiError ? e.message : 'The factory cannot be reached. Is the backend running?';
    }

    downloading = false;
  }
</script>

<section aria-labelledby="evidence-heading" id="evidence">
  <h2 id="evidence-heading">Evidence</h2>
  <div class="panel evidence">
    {#if instead !== null}
      <p class="evidence-none" class:missing={evidence.state === 'Refused'} id="evidence-none">
        <Icon name={evidence.state === 'Refused' ? 'alert' : 'info'} /><span>{instead}</span>
      </p>
    {:else}
      <p class="evidence-hash">
        <span class="mono" id="evidence-sha256" aria-label="SHA-256 of the evidence bundle">{evidence.sha256}</span>
        <span class="evidence-check" class:missing={check !== null && !check.intact} id="evidence-check" aria-live="polite">
          {#if checking}
            Checking…
          {:else if check !== null}
            <Icon name={check.intact ? 'check' : 'alert'} />{checkText(check)}<span class="hint"> · checked {new Date(check.checkedAt).toLocaleTimeString()}</span>
          {/if}
        </span>
      </p>
      {#if check !== null && !check.intact}
        <ul class="evidence-mismatches" id="evidence-mismatches">
          {#each check.mismatches as name (name)}
            <li class="missing mono">{name}</li>
          {/each}
        </ul>
      {/if}
      <p class="hint" id="evidence-meta">
        Written {evidence.writtenAt ? new Date(evidence.writtenAt).toLocaleString() : ''}{evidence.size !== null ? ` · ${fileSize(evidence.size)}` : ''}
      </p>
      {#if missing.length > 0}
        <ul class="evidence-missing" id="evidence-missing">
          {#each missing as file (file.path)}
            <li><span class="mono">{file.path}</span>{file.reason ? ` – ${file.reason}` : ''}</li>
          {/each}
        </ul>
      {/if}
      <div class="actions evidence-actions">
        <button class="button" id="evidence-download" disabled={downloading} onclick={download}>{downloading ? 'Downloading…' : 'Download evidence'}</button>
        <button class="button" id="evidence-check-again" disabled={checking} onclick={runCheck}>Check again</button>
      </div>
    {/if}
    {#if problem}
      <p class="problems" role="alert">{problem}</p>
    {/if}
  </div>
</section>

