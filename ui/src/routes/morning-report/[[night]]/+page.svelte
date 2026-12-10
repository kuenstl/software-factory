<script lang="ts">
  import { countRuns, nightName, runStateClass, scenarioScore, testResult, thousands } from '#lib/format.ts';
  import { pageHref } from '#lib/routes.ts';
  import { base } from '#lib/paths.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const report = $derived(data.report);
  const rows = $derived(report.rows);
  const findings = $derived(rows.filter((r) => r.guardFindings.length > 0 || r.scenarioFailures.length > 0));
  const runById = $derived(new Map(rows.map((r) => [r.run.id, r])));
</script>

<svelte:head><title>Morning report · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Morning report</h1>
    <span class="tally">{nightName(report.night)}</span>
  </div>
  <p class="lead">What ran last night, what failed and why, the hidden-scenario scores and the A/B results.</p>
</header>

{#if rows.length === 0}
  <p class="panel empty-line">No runs in the night of {nightName(report.night)}. <a href={pageHref('runs', base())}>Start runs</a>.</p>
{:else}
  <ul class="ready panel" aria-label="Summary" id="summary">
    <li class="state filled">{countRuns(rows, 'Succeeded')} succeeded</li>
    <li class="state" class:bad={countRuns(rows, 'Rejected') > 0}>{countRuns(rows, 'Rejected')} rejected</li>
    <li class="state" class:bad={countRuns(rows, 'Failed') > 0}>{countRuns(rows, 'Failed')} failed</li>
    {#if countRuns(rows, 'Cancelled') > 0}
      <li class="state bad">{countRuns(rows, 'Cancelled')} stopped</li>
    {/if}
    <li class="state">{countRuns(rows, 'Planned', 'Running')} not finished</li>
  </ul>

  <section aria-labelledby="runs-heading">
    <h2 id="runs-heading">Runs</h2>
    <div class="table-wrap">
      <table class="table stack" id="report">
        <thead><tr><th>Run</th><th>Ticket</th><th>Version</th><th>State</th><th>Hidden scenarios</th><th>Tests</th><th class="num">Tokens</th><th>Pull request</th></tr></thead>
        <tbody>
          {#each rows as row (row.run.id)}
            <tr>
              <td class="key">{row.run.id}</td>
              <td class="key">{row.run.ticketKey}</td>
              <td class="mono">{row.run.runType} {row.run.promptVersion}</td>
              <td>
                <span class="state {runStateClass(row.run.status)}">{row.run.status}</span>
                {#if row.failureCategory}
                  <span class="detail">{row.failureCategory}</span>
                {/if}
              </td>
              <td data-label="Hidden scenarios">{scenarioScore(row)}</td>
              <td data-label="Tests">{testResult(row)}</td>
              <td class="num" data-label="Tokens">{row.tokens === null ? '–' : thousands(row.tokens)}</td>
              <td data-label="Pull request">{row.pullRequestId !== null ? `#${row.pullRequestId} ${row.branch ?? ''}` : row.branch !== null ? `${row.branch} (no pull request)` : '–'}</td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
  </section>

  {#if findings.length > 0}
    <section aria-labelledby="findings-heading">
      <h2 id="findings-heading">Patch guard and hidden scenarios</h2>
      {#each findings as row (row.run.id)}
        <div class="finding">
          <h3><span class="mono">{row.run.ticketKey}</span>, run {row.run.id} ({row.run.promptVersion})</h3>
          <ul class="problems">
            {#each row.guardFindings as finding, i (i)}
              <li>Patch guard {finding}</li>
            {/each}
            {#each row.scenarioFailures as failure, i (i)}
              <li>Hidden scenario failed: {failure}</li>
            {/each}
          </ul>
        </div>
      {/each}
    </section>
  {/if}

  {#if report.findings.length > 0}
    <section aria-labelledby="findings-list-heading">
      <h2 id="findings-list-heading">Findings <span class="tally">{report.findings.length}</span></h2>
      <p class="detail">From report-level runs such as the tech-debt scan. Nothing was changed; each finding is a candidate for a new ticket.</p>
      <div class="table-wrap">
        <table class="table stack" id="scan-findings">
          <thead><tr><th>Run</th><th>Ticket</th><th>Finding</th></tr></thead>
          <tbody>
            {#each report.findings as finding, i (i)}
              <tr><td class="key">{finding.runId}</td><td class="key">{finding.ticketKey} <span class="detail">{finding.runType}</span></td><td>{finding.text}</td></tr>
            {/each}
          </tbody>
        </table>
      </div>
    </section>
  {/if}

  {#if report.experiments.length > 0}
    <section aria-labelledby="ab-heading">
      <h2 id="ab-heading">A/B comparisons</h2>
      {#each report.experiments as experiment (experiment.group)}
        {@const better = experiment.better === null ? undefined : runById.get(experiment.better)}
        <div class="panel ab" id={experiment.group}>
          <p>
            <span class="mono">{experiment.ticketKey}</span>:
            {#each experiment.runIds as id (id)}
              {@const row = runById.get(id)}
              {#if row}
                <span class="variant">{row.run.promptVersion} {row.scenariosTotal ? scenarioScore(row) : row.run.status.toLowerCase()}</span>
              {/if}
            {/each}
          </p>
          <p class="state" class:filled={better !== undefined}>
            {better === undefined ? 'No winner: no version could be scored' : `Better: ${better.run.promptVersion} (higher scenario score, then fewer tokens)`}
          </p>
        </div>
      {/each}
    </section>
  {/if}

  {#if report.suggestions.length > 0}
    <section aria-labelledby="suggestions-heading">
      <h2 id="suggestions-heading">Suggested improvements</h2>
      <div class="table-wrap">
        <table class="table stack" id="suggestions">
          <thead><tr><th>Ticket</th><th>Open question</th><th>Improve</th></tr></thead>
          <tbody>
            {#each report.suggestions as suggestion, i (i)}
              <tr><td class="key">{suggestion.ticketKey}</td><td>{suggestion.question}</td><td data-label="Improve">{suggestion.target}</td></tr>
            {/each}
          </tbody>
        </table>
      </div>
    </section>
  {/if}
{/if}
