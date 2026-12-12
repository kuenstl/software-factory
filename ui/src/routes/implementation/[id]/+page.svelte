<script lang="ts">
  import { goto } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import Breadcrumb from '#lib/components/Breadcrumb.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import { outsidePlan, plural, runStateClass, scenarioScore, sentenceCase, testResult, thousands, trajectoryLine } from '#lib/format.ts';
  import { base } from '#lib/paths.ts';
  import { elapsedText } from '#lib/plan.ts';
  import { pageHref } from '#lib/routes.ts';
  import type { PlanRunsResponse } from '#lib/types.ts';
  import type { PageData } from './$types';

  // One run: what it did and why it stopped (REQ-006 AC9). Everything the agent wrote is text only (QUAL-004).
  let { data }: { data: PageData } = $props();
  const detail = $derived(data.detail);
  const row = $derived(detail.row);
  const run = $derived(row.run);
  const trajectory = $derived(detail.trajectory.map(trajectoryLine).join('\n'));

  // While the run runs: what it is doing, read again on every "progress" announcement (REQ-006 AC11).
  const progress = $derived(detail.ended ? null : detail.progress);
  const liveTrajectory = $derived(progress ? progress.trajectory.map(trajectoryLine).join('\n') : '');
  const fromBuildAgent = $derived(run.executor === 'build-agent');
  let now = $state(Date.now());
  $effect(() => {
    if (!progress) {
      return;
    }

    now = Date.now();
    const timer = setInterval(() => (now = Date.now()), 1000);
    return () => clearInterval(timer);
  });

  // The live trajectory stays at its end while the reader is there; scrolled up, it stays put.
  let liveText = $state<HTMLPreElement>();
  let atEnd = true;
  function onLiveScroll() {
    if (liveText) {
      atEnd = liveText.scrollTop + liveText.clientHeight >= liveText.scrollHeight - 4;
    }
  }
  $effect(() => {
    void liveTrajectory;
    if (liveText && atEnd) {
      liveText.scrollTop = liveText.scrollHeight;
    }
  });

  // A failed or cancelled run starts again with one button (REQ-003 AC11): same ticket, run type, prompt version and executor.
  let again = $state(false);
  let againProblems = $state<string[]>([]);

  async function runAgain() {
    again = true;
    againProblems = [];
    let response: PlanRunsResponse | undefined;
    const refused = await attempt(async () => (response = await send<PlanRunsResponse>('POST', `/runs/${run.id}/again`)));
    if (refused !== null || !response) {
      againProblems = [refused ?? 'The factory gave no answer.'];
    } else if (!response.accepted) {
      againProblems = response.problems;
    } else {
      await goto(pageHref(`implementation/${response.runs[0].id}`, base()));
    }

    again = false;
  }
</script>

<svelte:head><title>Run {run.id} · Software Factory</title></svelte:head>

<header class="page-head">
  <Breadcrumb section="implementation" current="Run {run.id}" />
  <div class="page-title">
    <h1>Run {run.id}</h1>
    <span class="state {runStateClass(run.status)}" id="run-state">{run.status}</span>
  </div>
  <p class="lead">
    <a class="key" href={pageHref(`refinement/${run.ticketKey}`, base())}>{run.ticketKey}</a>
    · {run.runType} · <span class="mono">{run.promptVersion}</span> · {run.executor}.
  </p>
  {#if run.fixOfRunId}
    <!-- REQ-nj7d AC7: a review fix adds a commit to the pull request of the run it fixes. -->
    <p class="lead" id="fix-of">
      A review fix: it addresses the accepted findings on the pull request of
      <a href={pageHref(`implementation/${run.fixOfRunId}`, base())}>run {run.fixOfRunId}</a> and adds one commit to its branch.
    </p>
  {/if}
</header>

{#if !detail.ended && progress}
  <section class="panel writing" id="progress" aria-labelledby="progress-heading" aria-busy="true">
    <div class="writing-head">
      <span class="spinner" aria-hidden="true"></span>
      <h2 id="progress-heading">Running</h2>
      <span class="tally" id="progress-elapsed" aria-label="Time since the run started">{elapsedText(now - Date.parse(progress.startedAt))}</span>
    </div>
    <p class="writing-step" role="status" aria-live="polite" id="progress-phase">
      {sentenceCase(progress.phase)}… <span class="hint">for {elapsedText(now - Date.parse(progress.phaseStartedAt))}</span>
    </p>
    {#if progress.tokens !== null}
      <p class="hint" id="progress-tokens">{thousands(progress.tokens)}{row.tokenBudget !== null ? ` of ${thousands(row.tokenBudget)}` : ''} tokens so far</p>
    {/if}
    <p class="hint">This page follows the run; once it ends, it shows what the run did and why it stopped.</p>
  </section>

  <section aria-labelledby="live-trajectory-heading">
    <h2 id="live-trajectory-heading">Trajectory so far</h2>
    {#if progress.trajectory.length > 0}
      <div class="run-text">
        <p class="detail">
          {progress.trajectory.length < progress.trajectoryLines ? `The last ${progress.trajectory.length} of ${progress.trajectoryLines} entries` : `${progress.trajectoryLines} ${progress.trajectoryLines === 1 ? 'entry' : 'entries'}`}, oldest first.
        </p>
        <pre id="live-trajectory" bind:this={liveText} onscroll={onLiveScroll}>{liveTrajectory}</pre>
      </div>
    {:else}
      <p class="empty"><Icon name="info" /><span>{fromBuildAgent ? "The build agent sends the agent's trajectory when the build ends." : 'The agent has written nothing yet.'}</span></p>
    {/if}
  </section>
{:else if !detail.ended}
  <p class="empty" id="not-ended">
    <Icon name="info" /><span>{run.status === 'Planned'
        ? 'The run has not started: it is waiting for a free slot. This page follows it once it starts.'
        : "The run is running, but this factory has no progress of it: the backend restarted while it ran. This page shows what it did once it ends."}</span>
  </p>
{:else}
  <section aria-labelledby="outcome-heading">
    <h2 id="outcome-heading">How it stopped</h2>
    <div class="table-wrap">
      <table class="table keyed" id="outcome">
        <tbody>
          <tr><th>Stopped</th><td>{row.stopReason ? sentenceCase(row.stopReason) : '–'}{row.failureCategory ? ` · cause: ${row.failureCategory}` : ''}</td></tr>
          <tr><th>Summary</th><td id="summary">{detail.summary || '–'}</td></tr>
          <tr><th>Ran</th><td>{row.duration ?? '–'}{row.steps !== null ? ` · ${plural(row.steps, 'step')}` : ''}</td></tr>
          <tr>
            <th>Tokens</th>
            <td>{row.tokens === null ? '–' : thousands(row.tokens)}{row.tokens !== null && row.tokenBudget !== null ? ` of ${thousands(row.tokenBudget)}` : ''}</td>
          </tr>
          <tr><th>Model</th><td>{#if detail.model}<span class="mono">{detail.model}</span>{:else}The runtime's default{/if}</td></tr>
          {#if detail.baseCommit}
            <tr><th>Base commit</th><td class="mono">{detail.baseCommit}</td></tr>
          {/if}
          <tr><th>Hidden scenarios</th><td>{row.scenariosTotal ? `${scenarioScore(row)} passed` : '–'}</td></tr>
          <tr><th>Verified tests</th><td>{testResult(row)}</td></tr>
          <tr>
            <th>Published</th>
            <td>
              {#if row.pullRequestId !== null}
                <a href="{pageHref('review', base())}?pr={row.pullRequestId}">Pull request #{row.pullRequestId}</a>
              {:else if row.branch !== null}
                Branch <span class="mono">{row.branch}</span>, no pull request
              {:else}
                Nothing
              {/if}
            </td>
          </tr>
        </tbody>
      </table>
    </div>
    {#if run.status === 'Failed' || run.status === 'Cancelled'}
      <div class="run-again" id="run-again">
        {#if againProblems.length > 0}
          <ul class="problems" role="alert">
            {#each againProblems as text, i (i)}
              <li>{text}</li>
            {/each}
          </ul>
        {/if}
        <div class="actions">
          <button class="button primary" id="run-again-button" disabled={again} onclick={runAgain}>{again ? 'Starting…' : 'Run again'}</button>
          <span class="hint">A new run of {run.ticketKey} with {run.runType} <span class="mono">{run.promptVersion}</span> on {run.executor}, from the start.</span>
        </div>
      </div>
    {/if}
  </section>

  {#if row.guardFindings.length > 0 || row.scenarioFailures.length > 0 || row.unplannedFiles.length > 0}
    <section aria-labelledby="checks-heading">
      <h2 id="checks-heading">Checks</h2>
      <ul class="panel run-list" id="checks">
        {#each row.guardFindings as finding, i (i)}
          <li class="missing">Patch guard: {finding}</li>
        {/each}
        {#each row.scenarioFailures as failure, i (i)}
          <li class="missing">Hidden scenario failed: {failure}</li>
        {/each}
        {#if row.unplannedFiles.length > 0}
          <li>{sentenceCase(outsidePlan(row))}: {#each row.unplannedFiles as file, i (file)}{#if i > 0},{' '}{/if}<span class="mono">{file}</span>{/each}</li>
        {/if}
      </ul>
    </section>
  {/if}

  {#if detail.openQuestions.length > 0}
    <section aria-labelledby="questions-heading">
      <h2 id="questions-heading">Open questions</h2>
      <ul class="panel run-list" id="open-questions">
        {#each detail.openQuestions as question, i (i)}
          <li>{question}</li>
        {/each}
      </ul>
    </section>
  {/if}

  <section aria-labelledby="steps-heading">
    <h2 id="steps-heading">Steps taken</h2>
    {#if detail.stepsTaken.length > 0}
      <ol class="panel run-list" id="steps">
        {#each detail.stepsTaken as step, i (i)}
          <li>{step}</li>
        {/each}
      </ol>
    {:else}
      <p class="empty"><Icon name="info" /><span>The run report lists no steps. The trajectory below shows what the agent did.</span></p>
    {/if}
  </section>

  <section aria-labelledby="tests-heading">
    <h2 id="tests-heading">Tests</h2>
    {#if detail.testOutput}
      <div class="run-text">
        <p class="detail">{#if detail.testCommand}<span class="mono">{detail.testCommand}</span>{', '}{/if}{row.verified ? 'run by the verification on a clean checkout' : "the executor's own run"}; the end of its output:</p>
        <pre id="test-output">{detail.testOutput}</pre>
      </div>
    {:else}
      <p class="empty"><Icon name="info" /><span>No test output: the tests did not run.</span></p>
    {/if}
  </section>

  <section aria-labelledby="patch-heading">
    <h2 id="patch-heading">Patch</h2>
    {#if detail.patch}
      <div class="run-text"><pre id="patch">{detail.patch}</pre></div>
    {:else}
      <p class="empty"><Icon name="info" /><span>The agent changed no file.</span></p>
    {/if}
  </section>

  <section aria-labelledby="trajectory-heading">
    <h2 id="trajectory-heading">Trajectory</h2>
    {#if detail.trajectory.length > 0}
      <div class="run-text">
        <p class="detail">
          {detail.trajectory.length < detail.trajectoryLines ? `The last ${detail.trajectory.length} of ${detail.trajectoryLines} entries` : `${detail.trajectoryLines} ${detail.trajectoryLines === 1 ? 'entry' : 'entries'}`}, oldest first.
        </p>
        <pre id="trajectory">{trajectory}</pre>
      </div>
    {:else}
      <p class="empty"><Icon name="info" /><span>No trajectory was recorded for this run.</span></p>
    {/if}
  </section>
{/if}
