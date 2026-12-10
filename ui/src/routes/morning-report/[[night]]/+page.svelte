<script lang="ts">
  import Icon from '#lib/components/Icon.svelte';
  import { countRuns, nightAfter, nightName, plural, runProblems, runStateClass, scenarioScore, testResult, thousands, today } from '#lib/format.ts';
  import { pageHref } from '#lib/routes.ts';
  import { base } from '#lib/paths.ts';
  import type { PageData } from './$types';

  // The Implementation stage (REQ-016 stage III): the morning report of one night (REQ-006).
  let { data }: { data: PageData } = $props();
  const report = $derived(data.report);
  const rows = $derived(report.rows);
  const runById = $derived(new Map(rows.map((r) => [r.run.id, r])));
  const before = $derived(nightAfter(report.night, -1));
  const after = $derived(nightAfter(report.night, 1));
  // Pull requests with findings to decide on: the Review stage's count (REQ-016).
  const toReview = $derived(data.overview?.stages.find((s) => s.stage === 4)?.count ?? 0);
</script>

<svelte:head><title>Implementation · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Implementation</h1>
    <nav class="nights" aria-label="Nights">
      <a class="button quiet night-step" href={pageHref(`morning-report/${before}`, base())} aria-label="Night before, {nightName(before)}" title="Night before"><Icon name="chevron-left" /></a>
      <span class="tally" id="night">Morning report · {nightName(report.night)}</span>
      {#if after <= today()}
        <a class="button quiet night-step" href={pageHref(`morning-report/${after}`, base())} aria-label="Night after, {nightName(after)}" title="Night after"><Icon name="chevron-right" /></a>
      {/if}
    </nav>
  </div>
  <p class="lead">The runs of this night: how each one stopped, what the checks found, and which prompt version did better.</p>
</header>

{#if rows.length === 0}
  <p class="empty"><Icon name="info" /><span>No runs in the night of {nightName(report.night)}. <a href={pageHref('runs', base())}>Start runs</a>.</span></p>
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
                <span class="detail">Run {row.run.id} · <span class="mono">{row.run.promptVersion}</span> · {row.run.runType}</span>
                {#if row.pullRequestId !== null}
                  <a class="detail pr-link" href="{pageHref('review', base())}#pr-{row.pullRequestId}" title={row.branch ?? undefined}>Pull request #{row.pullRequestId}</a>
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
  </section>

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
          <h3 class="mono">{experiment.ticketKey}</h3>
          <ul class="variants">
            {#each experiment.runIds as id (id)}
              {@const row = runById.get(id)}
              {#if row}
                <li class:winner={row === better}>
                  <span class="mono">{row.run.promptVersion}</span>
                  <span>{row.scenariosTotal ? `${scenarioScore(row)} hidden scenarios` : row.run.status.toLowerCase()}</span>
                  {#if row.tokens !== null}<span class="detail">{thousands(row.tokens)} tokens</span>{/if}
                </li>
              {/if}
            {/each}
          </ul>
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

  {#if toReview > 0}
    <p class="panel next-step" id="next-step">
      <span>{toReview === 1 ? '1 pull request has' : `${toReview} pull requests have`} findings to decide on.</span>
      <a class="button primary" href={pageHref('review', base())}>Open the review board</a>
    </p>
  {/if}
{/if}
