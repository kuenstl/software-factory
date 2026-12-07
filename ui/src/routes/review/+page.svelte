<script lang="ts">
  import { invalidateAll } from '$app/navigation';
  import { attempt, send, UNREACHABLE } from '#lib/api.ts';
  import { plural, tierText } from '#lib/format.ts';
  import { base } from '#lib/paths.ts';
  import type { Finding } from '#lib/types.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const board = $derived(data.board);

  let busy = $state(false);
  let problem = $state<string | null>(null);

  /**
   * Runs a write and reloads the board when the backend answered, done or refused, as the Blazor page did;
   * a refusal stays on screen. When it cannot be reached the board stays as it was, with the reason.
   */
  async function write(action: () => Promise<unknown>) {
    busy = true;
    problem = null;
    const refused = await attempt(action);
    if (refused !== UNREACHABLE) {
      await invalidateAll();
    }

    problem = refused;
    busy = false;
  }

  const decide = (finding: Finding, accept: boolean) => write(() => send('POST', `/review/findings/${finding.id}/decision`, { accept }));
  const post = (pullRequest: number) => write(() => send('POST', `/review/pull-requests/${pullRequest}/post`));
  const review = (pullRequest: number) => write(() => send('POST', `/review/pull-requests/${pullRequest}/review`));
</script>

<svelte:head><title>Review · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Review</h1>
    <span class="tally">{plural(board.length, 'open pull request')}</span>
  </div>
  <p class="lead">Factory pull requests split into hunks, highest risk first. Two independent reviewer passes; only findings both agree on are shown. Nothing reaches Bitbucket until you post it, and nothing is ever merged here.</p>
</header>

{#if problem}
  <p class="field-problem" role="alert">{problem}</p>
{/if}

{#if board.length === 0}
  <p class="panel empty-line">No open factory pull request. Successful night runs open them; see the <a href="{base()}/morning-report">morning report</a>.</p>
{/if}

{#each board as entry (entry.pullRequestId)}
  {@const id = entry.pullRequestId}
  {@const accepted = entry.findings.filter((f) => f.status === 'Accepted').length}
  <section class="review" id="pr-{id}" aria-labelledby="pr-{id}-title">
    <div class="section-head">
      <h2 id="pr-{id}-title"><span class="mono">#{id}</span> {entry.title}</h2>
    </div>
    <p class="review-meta">
      <span class="mono">{entry.fromBranch}</span> → <span class="mono">{entry.toBranch}</span>
      {#if entry.review}
        <span>· {plural(entry.findings.length, 'finding')} kept, {entry.review.droppedFindings} dropped (only one pass)</span>
      {/if}
    </p>
    <div class="actions">
      <button class="button primary" id="post-{id}" disabled={accepted === 0 || busy} onclick={() => post(id)}>Post {plural(accepted, 'accepted finding')} to Bitbucket</button>
      <button class="button quiet" disabled={busy} onclick={() => review(id)}>{entry.review ? 'Review again' : 'Review'}</button>
    </div>

    {#if entry.review}
      {@const hunks = entry.review.hunks}
      <ol class="hunks">
        {#each hunks as hunk, index (index)}
          {@const findings = entry.findings.filter((f) => f.hunkIndex === index)}
          <li class="panel hunk tier-{hunk.tier.toLowerCase()}">
            <div class="hunk-head">
              <span class="tier">{hunk.tier}</span>
              <span class="mono path">{hunk.filePath}</span>
              {#if hunk.contextName.length > 0}
                <span class="mono member">{hunk.contextName}</span>
              {/if}
            </div>
            <p class="hunk-why">
              {tierText(hunk)}
              {#each [...hunk.signals, ...hunk.categories] as signal, i (i)}
                <span class="signal">{signal}</span>
              {/each}
            </p>

            {#if findings.length > 0}
              <ul class="findings">
                {#each findings as finding (finding.id)}
                  <li class="finding-row" id="finding-{finding.id}">
                    <span class="severity sev-{finding.severity.toLowerCase()}">{finding.severity}</span>
                    <span class="reason"><span class="mono">line {finding.line}</span> {finding.reason} <span class="detail">{finding.category}</span></span>
                    <span class="decision">
                      {#if finding.status === 'Posted'}
                        <span class="state filled">Posted</span>
                      {:else}
                        <button class="button quiet" class:chosen={finding.status === 'Accepted'} aria-pressed={finding.status === 'Accepted'} disabled={busy} onclick={() => decide(finding, true)}>Accept</button>
                        <button class="button quiet" class:chosen={finding.status === 'Dismissed'} aria-pressed={finding.status === 'Dismissed'} disabled={busy} onclick={() => decide(finding, false)}>Dismiss</button>
                      {/if}
                    </span>
                  </li>
                {/each}
              </ul>
            {/if}

            <details class="hunk-code">
              <summary>Diff and context</summary>
              <pre>{hunk.diff}</pre>
              <h3>{hunk.contextName.length > 0 ? `Context: ${hunk.contextName}` : 'Context'}</h3>
              <pre>{hunk.context}</pre>
              <h3>Spec section given to the reviewer</h3>
              <pre>{hunk.specSection}</pre>
            </details>
          </li>
        {/each}
      </ol>

      {@const orphans = entry.findings.filter((f) => f.hunkIndex < 0 || f.hunkIndex >= hunks.length)}
      {#if orphans.length > 0}
        <div class="panel hunk" id="pr-{id}-orphans">
          <div class="hunk-head"><span class="tier">Earlier findings</span></div>
          <p class="hunk-why">Decided before the last review; their file is no longer in the diff.</p>
          <ul class="findings">
            {#each orphans as finding (finding.id)}
              <li class="finding-row">
                <span class="severity sev-{finding.severity.toLowerCase()}">{finding.severity}</span>
                <span class="reason"><span class="mono">{finding.filePath} line {finding.line}</span> {finding.reason}</span>
                <span class="decision"><span class="state" class:filled={finding.status !== 'Dismissed'}>{finding.status}</span></span>
              </li>
            {/each}
          </ul>
        </div>
      {/if}
    {/if}
  </section>
{/each}
