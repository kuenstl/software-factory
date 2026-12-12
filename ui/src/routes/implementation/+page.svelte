<script lang="ts">
  import Icon from '#lib/components/Icon.svelte';
  import { countRuns, outsidePlan, plural, runProblems, runStateClass, scenarioScore, testResult, thousands } from '#lib/format.ts';
  import { pageHref } from '#lib/routes.ts';
  import { base } from '#lib/paths.ts';
  import type { PageData } from './$types';

  // The Implementation stage (REQ-016 stage III): the latest runs (REQ-006).
  let { data }: { data: PageData } = $props();
  const rows = $derived(data.list.rows);
  // Pull requests with findings to decide on: the Review stage's count (REQ-016).
  const toReview = $derived(data.overview?.stages.find((s) => s.stage === 4)?.count ?? 0);
</script>

<svelte:head><title>Implementation · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Implementation</h1>
    <span class="tally" id="latest">{data.list.older === null ? plural(rows.length, 'run') : `Latest ${rows.length} runs`}</span>
  </div>
  <p class="lead">The latest runs, newest first: how each one stopped and what its checks found. A/B comparisons and what to improve are on the <a href={pageHref('metrics', base())}>metrics</a> page.</p>
</header>

{#if toReview > 0}
  <p class="panel next-step" id="next-step">
    <span>{toReview === 1 ? '1 pull request has' : `${toReview} pull requests have`} findings to decide on.</span>
    <a class="button primary" href={pageHref('review', base())}>Open the review board</a>
  </p>
{/if}

{#if rows.length === 0}
  <p class="empty"><Icon name="info" /><span>No runs yet. <a href={pageHref('plan', base())}>Approve a plan</a>: approving starts its run.</span></p>
{:else}
  <ul class="ready panel" aria-label="Summary" id="summary">
    <li class="state filled">{countRuns(rows, 'Succeeded')} succeeded</li>
    <li class="state" class:bad={countRuns(rows, 'Rejected') > 0}>{countRuns(rows, 'Rejected')} rejected</li>
    <li class="state" class:bad={countRuns(rows, 'Failed') > 0}>{countRuns(rows, 'Failed')} failed</li>
    {#if countRuns(rows, 'Cancelled') > 0}
      <li class="state bad">{countRuns(rows, 'Cancelled')} stopped</li>
    {/if}
    <li class="state">{countRuns(rows, 'Planned')} planned</li>
    <li class="state">{countRuns(rows, 'Running')} running</li>
  </ul>

  <section aria-labelledby="runs-heading">
    <h2 id="runs-heading">Runs</h2>
    <div class="table-wrap">
      <table class="table stack runs-report" id="report">
        <thead><tr><th>Ticket</th><th>State</th><th>Stopped</th><th>Checks</th><th class="num">Tokens</th></tr></thead>
        <tbody>
          {#each rows as row (row.run.id)}
            {@const problems = runProblems(row)}
            <tr>
              <td>
                <a class="key" href={pageHref(`refinement/${row.run.ticketKey}`, base())}>{row.run.ticketKey}</a>
                <span class="detail"><a href={pageHref(`implementation/${row.run.id}`, base())}>Run {row.run.id}</a> · <span class="mono">{row.run.promptVersion}</span> · {row.run.runType}</span>
                {#if row.pullRequestId !== null}
                  <a class="detail pr-link" href="{pageHref('review', base())}?pr={row.pullRequestId}" title={row.branch ?? undefined}>Pull request #{row.pullRequestId}</a>
                {:else if row.branch !== null}
                  <span class="detail">Branch <span class="mono">{row.branch}</span>, no pull request</span>
                {/if}
              </td>
              <td class="run-state">
                <span class="state {runStateClass(row.run.status)}">{row.run.status}</span>
                {#if row.failureCategory}
                  <span class="detail">{row.failureCategory}</span>
                {/if}
                {#if problems}
                  <details class="run-problems">
                    <summary><span class="state bad">{problems}</span><span class="toggle">Details</span></summary>
                    <ul>
                      {#each row.scenarioFailures as failure, i (i)}
                        <li>Hidden scenario: {failure}</li>
                      {/each}
                      {#each row.guardFindings as finding, i (i)}
                        <li>Patch guard: {finding}</li>
                      {/each}
                    </ul>
                  </details>
                {/if}
              </td>
              <td data-label="Stopped">
                {row.stopReason ? row.stopReason[0].toUpperCase() + row.stopReason.slice(1) : '–'}
                {#if row.steps !== null}
                  <span class="detail">{plural(row.steps, 'step')}{row.duration ? ` · ${row.duration}` : ''}</span>
                {/if}
              </td>
              <td class="checks" data-label="Checks">
                {row.scenariosTotal ? `${scenarioScore(row)} hidden scenarios` : '–'}
                {#if row.verified}<span class="detail">Tests {testResult(row)}</span>{/if}
                {#if row.unplannedFiles.length > 0}
                  <details class="run-problems unplanned-files">
                    <summary><span class="detail">{outsidePlan(row)}</span><span class="toggle">Files</span></summary>
                    <ul>
                      {#each row.unplannedFiles as file (file)}
                        <li class="mono">{file}</li>
                      {/each}
                    </ul>
                  </details>
                {/if}
              </td>
              <td class="num" data-label="Tokens">
                {row.tokens === null ? '–' : thousands(row.tokens)}
                {#if row.tokens !== null && row.tokenBudget !== null}
                  <span class="detail">of {thousands(row.tokenBudget)}</span>
                {/if}
              </td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
    {#if data.list.older !== null}
      <p class="load-older">
        <a class="button" id="load-older" href="{pageHref('implementation', base())}?from={data.list.older}" data-sveltekit-noscroll data-sveltekit-keepfocus>Load older runs</a>
      </p>
    {/if}
  </section>
{/if}
