<!--
  One kept finding with its decision (REQ-007 AC5, REQ-026 AC3, AC12, ADR-9zw9): a callout that stands apart from
  the diff lines, its severity and its state each a dot and a word. The reason is reviewer output: text only.
-->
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

  const serious = $derived(finding.severity === 'Critical' || finding.severity === 'Major');
  const confidence = $derived(confidenceText(finding));
  const stateWord = $derived(
    { Open: 'Open', Accepted: 'Will be posted', Posted: 'Posted', Dismissed: 'Dismissed' }[finding.status] ?? finding.status
  );
</script>

<li class="finding-row status-{finding.status.toLowerCase()}" class:serious class:current id="finding-{finding.id}">
  <div class="finding-body">
    <p class="finding-head">
      <span class="state severity sev-{finding.severity.toLowerCase()}" class:bad={serious}>{finding.severity}</span>
      <span class="finding-category">
        {finding.category}{#if confidence}<span> · {confidence}</span>{/if}{#if showLine}<span> · <span class="mono">line {finding.line}</span></span>{/if}
      </span>
    </p>
    <p class="reason">{finding.reason}</p>
  </div>
  <div class="decision">
    <span class="state" class:filled={finding.status === 'Accepted' || finding.status === 'Posted'}>{stateWord}</span>
    {#if finding.status !== 'Posted'}
      <button class="button quiet" class:chosen={finding.status === 'Accepted'} aria-pressed={finding.status === 'Accepted'} disabled={busy} onclick={() => ondecide(finding, true)}>Accept</button>
      <button class="button quiet" class:chosen={finding.status === 'Dismissed'} aria-pressed={finding.status === 'Dismissed'} disabled={busy} onclick={() => ondecide(finding, false)}>Dismiss</button>
    {/if}
  </div>
</li>
