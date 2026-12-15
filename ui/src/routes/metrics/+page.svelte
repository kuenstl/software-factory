<script lang="ts">
  import { percent, plural, ratioText, scenarioScore, thousands } from '#lib/format.ts';
  import { pageHref } from '#lib/routes.ts';
  import { base } from '#lib/paths.ts';
  import ReportRuns from '#lib/components/ReportRuns.svelte';
  import type { PageData } from './$types';

  // Team numbers of the factory (REQ-035): every speed number has a quality partner.
  let { data }: { data: PageData } = $props();
  const m = $derived(data.metrics);
  const report = $derived(data.report);
  const tokens = (n: number | null) => (n === null ? '–' : thousands(n));
</script>

<svelte:head><title>Metrics · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Metrics</h1>
    <span class="tally" id="ended">{plural(m.endedRuns, 'ended run')}</span>
  </div>
  <p class="lead">How the factory does, over every stored run. Every speed number has a quality partner. The numbers are for the team, never to rate a person. Compare prompt versions in the <a href={pageHref('runs', base())}>Prompt lab</a>.</p>
</header>

<ReportRuns runTypes={data.runTypes} tickets={data.tickets} />

{#if m.endedRuns === 0}
  <p class="panel empty-line" id="nothing-yet">
    Nothing to measure yet. Metrics appear once a run has ended. <a href={pageHref('plan', base())}>Approve a plan</a> to start one.
  </p>
{:else}
  <section aria-labelledby="lead-heading">
    <h2 id="lead-heading">Lead time</h2>
    <div class="table-wrap">
      <table class="table stack metrics" id="lead-time">
        <thead><tr><th>Metric</th><th class="num">Value</th><th>Counted</th></tr></thead>
        <tbody>
          <tr>
            <td class="metric">Median lead time</td>
            <td class="num" data-label="Value">{m.leadTime.medianLead ?? '–'}</td>
            <td data-label="Counted">From refinement start to AI review, {plural(m.leadTime.runs, 'finished run')}. <a href="#stations">Station times</a></td>
          </tr>
          <tr>
            <td class="metric">Flow efficiency</td>
            <td class="num" data-label="Value">{m.leadTime.flowEfficiency === null ? '–' : `${m.leadTime.flowEfficiency}%`}</td>
            <td data-label="Counted">{m.leadTime.work} working of {m.leadTime.lead} lead time; the rest is waiting.</td>
          </tr>
          <tr>
            <td class="metric">Median review time</td>
            <td class="num" data-label="Value">{m.leadTime.medianReview ?? '–'}</td>
            <td data-label="Counted">From a finished run to its AI review, {plural(m.leadTime.reviewedRuns, 'reviewed run')}.</td>
          </tr>
          <tr class="partner">
            <td class="metric">Rework <span class="detail">Quality partner</span></td>
            <td class="num" data-label="Value">{percent(m.leadTime.rework)}</td>
            <td data-label="Counted">{ratioText(m.leadTime.rework)} tickets needed more than one run; an A/B pair counts as one.</td>
          </tr>
        </tbody>
      </table>
    </div>
  </section>

  <section id="stations" aria-labelledby="stations-heading">
    <h2 id="stations-heading">Station times</h2>
    <p class="detail">Where a ticket's time goes, from refinement to review: waiting and working per station, and the bottleneck.</p>
    {#if report.flows.length === 0}
      <p class="panel empty-line">No finished runs yet. Station times appear once a run from an approved refinement has finished.</p>
    {:else}
      <h3 id="station-list-heading">Stations</h3>
      <div class="table-wrap">
        <table class="table stack" id="station-list">
          <thead><tr><th>Station</th><th class="num">Runs</th><th class="num">Median wait</th><th class="num">Median work</th><th class="num">Median lead time</th></tr></thead>
          <tbody>
            {#each report.stations as station (station.station)}
              <tr data-station={station.station}>
                <td>
                  {station.station}
                  {#if station.station === report.bottleneck}
                    <span class="state bad">Bottleneck</span>
                  {/if}
                </td>
                <td class="num" data-label="Runs">{station.runs}</td>
                <td class="num" data-label="Median wait">{station.medianWait}</td>
                <td class="num" data-label="Median work">{station.medianWork}</td>
                <td class="num" data-label="Median lead time">{station.medianLead}</td>
              </tr>
            {/each}
          </tbody>
        </table>
      </div>

      <h3 id="flows-heading">Runs</h3>
      <div class="table-wrap">
        <table class="table stack" id="flows">
          <thead>
            <tr>
              <th>Run</th><th>Ticket</th>
              {#each report.stationOrder as station (station)}
                <th class="num">{station}</th>
              {/each}
              <th class="num">Lead time</th>
            </tr>
          </thead>
          <tbody>
            {#each report.flows as flow (flow.runId)}
              <tr>
                <td class="key">{flow.runId}</td>
                <td class="key">{flow.ticketKey} <span class="detail">{flow.runType}</span></td>
                {#each report.stationOrder as station (station)}
                  {@const span = flow.stations.find((s) => s.station === station)}
                  <td class="num" data-label={station} title={span ? `wait ${span.wait}, work ${span.work}` : ''}>{span ? span.lead : '–'}</td>
                {/each}
                <td class="num" data-label="Lead time">{flow.lead}</td>
              </tr>
            {/each}
          </tbody>
        </table>
      </div>
      <p class="detail">
        Planning is all waiting: from approval until someone plans the run. Implementation waits for the night window or a free slot, then the executor works.
        Verification covers the patch guard, verification and publishing. Review is the AI review; the time a person takes to decide is not recorded.
      </p>
    {/if}
  </section>

  <section aria-labelledby="autonomy-heading">
    <h2 id="autonomy-heading">Autonomy and quality</h2>
    <div class="table-wrap">
      <table class="table stack metrics" id="autonomy">
        <thead><tr><th>Metric</th><th class="num">Value</th><th>Counted</th></tr></thead>
        <tbody>
          <tr>
            <td class="metric">Runs without help</td>
            <td class="num" data-label="Value">{percent(m.autonomy.withoutHelp)}</td>
            <td data-label="Counted">{ratioText(m.autonomy.withoutHelp)} ended runs succeeded on their own.</td>
          </tr>
          <tr class="partner">
            <td class="metric">Hidden scenarios passed <span class="detail">Quality partner</span></td>
            <td class="num" data-label="Value">{percent(m.autonomy.scenariosPassed)}</td>
            <td data-label="Counted">{ratioText(m.autonomy.scenariosPassed)} scenarios over all scored runs.</td>
          </tr>
          <tr class="partner">
            <td class="metric">Rejected by the patch guard <span class="detail">Quality partner</span></td>
            <td class="num" data-label="Value">{percent(m.autonomy.rejected)}</td>
            <td data-label="Counted">{ratioText(m.autonomy.rejected)} ended runs.</td>
          </tr>
          <tr class="partner">
            <td class="metric">Causes <span class="detail">Quality partner</span></td>
            <td class="num" data-label="Value">{m.autonomy.causes.reduce((sum, c) => sum + c.runs, 0)}</td>
            <td data-label="Counted" id="causes">
              {#if m.autonomy.causes.length === 0}
                No run went wrong.
              {:else}
                {m.autonomy.causes.map((c) => `${c.category} ${c.runs}`).join(' · ')}
              {/if}
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  </section>

  <section aria-labelledby="cost-heading">
    <h2 id="cost-heading">Cost</h2>
    <div class="table-wrap">
      <table class="table stack metrics" id="cost">
        <thead><tr><th>Metric</th><th class="num">Value</th><th>Counted</th></tr></thead>
        <tbody>
          <tr>
            <td class="metric">Tokens</td>
            <td class="num" data-label="Value">{thousands(m.cost.tokens)}</td>
            <td data-label="Counted">All ended runs. Cost is in tokens: the factory stores no prices.</td>
          </tr>
          <tr>
            <td class="metric">Median tokens per run</td>
            <td class="num" data-label="Value">{tokens(m.cost.medianPerRun)}</td>
            <td data-label="Counted">Ended runs with a result.</td>
          </tr>
          <tr>
            <td class="metric">Tokens per pull request</td>
            <td class="num" data-label="Value">{tokens(m.cost.perPullRequest)}</td>
            <td data-label="Counted">All tokens ÷ {plural(m.cost.pullRequests, 'pull request')}, failed runs included.</td>
          </tr>
          <tr class="partner">
            <td class="metric">Over budget <span class="detail">Quality partner</span></td>
            <td class="num" data-label="Value">{percent(m.cost.overBudget)}</td>
            <td data-label="Counted">{ratioText(m.cost.overBudget)} ended runs hit their token budget.</td>
          </tr>
        </tbody>
      </table>
    </div>
  </section>

  <section aria-labelledby="gates-heading">
    <h2 id="gates-heading">Gates and noise</h2>
    <div class="table-wrap">
      <table class="table stack metrics" id="gates">
        <thead><tr><th>Gate</th><th>Station</th><th class="num">Passed</th><th>Counted</th></tr></thead>
        <tbody>
          {#each m.gates as gate (gate.name)}
            <tr data-gate={gate.name}>
              <td class="metric">{gate.name}</td>
              <td data-label="Station">{gate.station}</td>
              <td class="num" data-label="Passed">{percent(gate.passed)}</td>
              <td data-label="Counted">{gate.passed.of === 0 ? 'Nothing checked yet.' : `${ratioText(gate.passed)} passed.`}</td>
            </tr>
          {/each}
          <tr id="noise">
            <td class="metric">AI review noise</td>
            <td data-label="Station">Review</td>
            <td class="num" data-label="Dismissed">{percent(m.noise)}</td>
            <td data-label="Counted">{m.noise.of === 0 ? 'No finding decided yet.' : `${ratioText(m.noise)} decided findings were dismissed. Keep it low, or people stop reading the reviewer.`}</td>
          </tr>
          <!-- REQ-035 AC10, ADR-h9xg: the noise after posting, measured by what the comments changed. -->
          <tr id="comments-acted-on">
            <td class="metric">Posted comments acted on</td>
            <td data-label="Station">Review</td>
            <td class="num" data-label="Dismissed">{percent(m.commentsActedOn)}</td>
            <td data-label="Counted">{m.commentsActedOn.of === 0 ? 'No finding posted yet.' : `${ratioText(m.commentsActedOn)} posted findings led to a change: a review fix or a later commit on their lines. The rest were ignored so far.`}</td>
          </tr>
        </tbody>
      </table>
    </div>
  </section>

  <section aria-labelledby="improve-heading">
    <h2 id="improve-heading">Improve the factory</h2>
    {#if m.experiments.length === 0 && m.findings.length === 0 && m.suggestions.length === 0}
      <p class="panel empty-line">No A/B comparison, finding or open question yet.</p>
    {/if}

    {#if m.experiments.length > 0}
      <h3 id="ab-heading">A/B comparisons</h3>
      {#each m.experiments as experiment (experiment.group)}
        {@const better = experiment.runs.find((r) => r.run.id === experiment.better)}
        <div class="panel ab" id={experiment.group}>
          <h4 class="mono">{experiment.ticketKey}</h4>
          <ul class="variants">
            {#each experiment.runs as row (row.run.id)}
              <li class:winner={row === better}>
                <span class="mono">{row.run.promptVersion}</span>
                <span>{row.run.status}</span>
                <span>{row.scenariosTotal ? `${scenarioScore(row)} hidden scenarios` : 'not scored'}</span>
                {#if row.tokens !== null}<span class="detail">{thousands(row.tokens)} tokens</span>{/if}
                {#if row.changedLines !== null}<span class="detail">{plural(row.changedLines, 'changed line')}</span>{/if}
              </li>
            {/each}
          </ul>
          <p class="state" class:filled={better !== undefined}>
            {experiment.waiting > 0
              ? `No winner yet: waiting for ${plural(experiment.waiting, 'run')} to end`
              : better === undefined
                ? 'No winner: no version could be scored'
                : `Better: ${better.run.promptVersion} (higher scenario score, then fewer tokens)`}
          </p>
        </div>
      {/each}
    {/if}

    {#if m.findings.length > 0}
      <h3 id="findings-list-heading">Findings <span class="tally">{m.findings.length}</span></h3>
      <p class="detail">From report-level runs such as the tech-debt scan. Nothing was changed; each finding is a candidate for a new ticket.</p>
      <div class="table-wrap">
        <table class="table stack" id="scan-findings">
          <thead><tr><th>Run</th><th>Ticket</th><th>Finding</th></tr></thead>
          <tbody>
            {#each m.findings as finding, i (i)}
              <tr><td class="key">{finding.runId}</td><td class="key">{finding.ticketKey} <span class="detail">{finding.runType}</span></td><td>{finding.text}</td></tr>
            {/each}
          </tbody>
        </table>
      </div>
    {/if}

    {#if m.suggestions.length > 0}
      <h3 id="suggestions-heading">Suggested improvements</h3>
      <div class="table-wrap">
        <table class="table stack" id="suggestions">
          <thead><tr><th>Ticket</th><th>Open question</th><th>Improve</th></tr></thead>
          <tbody>
            {#each m.suggestions as suggestion, i (i)}
              <tr><td class="key">{suggestion.ticketKey}</td><td>{suggestion.question}</td><td data-label="Improve">{suggestion.target}</td></tr>
            {/each}
          </tbody>
        </table>
      </div>
    {/if}
  </section>
{/if}
