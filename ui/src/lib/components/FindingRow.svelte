<!-- One kept finding with its decision (REQ-007 AC5, REQ-026 AC3, AC12). The reason is reviewer output: text only. -->
<script lang="ts">
  import { confidenceText } from '#lib/review-confidence.ts';
  import type { Finding } from '#lib/types.ts';

  let {
    finding,
    busy,
    current = false,
    showLine = false,
    ondecide
  }: {
    finding: Finding;
    busy: boolean;
    /** The finding the keyboard's `a` and `d` act on. */
    current?: boolean;
    /** Names the line: for a finding not shown below its line. */
    showLine?: boolean;
    ondecide: (finding: Finding, accept: boolean) => void;
  } = $props();
</script>

<li class="finding-row" class:current id="finding-{finding.id}">
  <span class="severity sev-{finding.severity.toLowerCase()}">{finding.severity}</span>
  <span class="reason">
    {#if showLine}<span class="mono">line {finding.line}</span>{/if}
    {finding.reason} <span class="detail">{finding.category}{confidenceText(finding) ? ` · ${confidenceText(finding)}` : ''}</span>
  </span>
  <span class="decision">
    {#if finding.status === 'Posted'}
      <span class="state filled">Posted</span>
    {:else}
      {#if finding.status === 'Accepted'}
        <span class="state filled">Will be posted</span>
      {:else if finding.status === 'Dismissed'}
        <span class="state">Dismissed</span>
      {/if}
      <button class="button quiet" class:chosen={finding.status === 'Accepted'} aria-pressed={finding.status === 'Accepted'} disabled={busy} onclick={() => ondecide(finding, true)}>Accept</button>
      <button class="button quiet" class:chosen={finding.status === 'Dismissed'} aria-pressed={finding.status === 'Dismissed'} disabled={busy} onclick={() => ondecide(finding, false)}>Dismiss</button>
    {/if}
  </span>
</li>
