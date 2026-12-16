<script lang="ts">
  import { goto, invalidateAll } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import Breadcrumb from '#lib/components/Breadcrumb.svelte';
  import EvidenceSection from '#lib/components/EvidenceSection.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import MarkdownBlocks from '#lib/components/markdown/MarkdownBlocks.svelte';
  import MarkdownInline from '#lib/components/markdown/MarkdownInline.svelte';
  import PatchView from '#lib/components/PatchView.svelte';
  import TestOutput from '#lib/components/TestOutput.svelte';
  import Trajectory from '#lib/components/Trajectory.svelte';
  import { escalationLine, roundLine } from '#lib/critic-rounds.ts';
  import { removedOn } from '#lib/evidence.ts';
  import { mutationScore, outsidePlan, plural, runStateClass, scenarioScore, sentenceCase, testResult, thousands } from '#lib/format.ts';
  import { parseInline, parseMarkdown } from '#lib/markdown.ts';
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

  // While the run runs: what it is doing, read again on every "progress" announcement (REQ-006 AC11).
  const progress = $derived(detail.ended ? null : detail.progress);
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

  // The test output opens by itself when the run did not succeed; a green run's output stays folded (REQ-006 AC12).
  const testsOpen = $derived(run.status !== 'Succeeded');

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

  // A planned or running run stops with one button, after one question (REQ-006 AC13).
  let confirmStop = $state<HTMLDialogElement>();
  let stopping = $state(false);
  let stopProblem = $state('');

  async function stopRun() {
    stopping = true;
    stopProblem = '';
    const refused = await attempt(() => send('POST', `/runs/${run.id}/stop`));
    if (refused !== null) {
      stopProblem = refused;
    } else {
      confirmStop?.close();
    }

    // Also after a refusal: the run may have ended meanwhile, and the page should say so.
    await invalidateAll();
    stopping = false;
  }

  const canRunAgain = $derived(run.status === 'Failed' || run.status === 'Cancelled');

  // A read report no longer waits on the overview (REQ-016 AC7); the navigation's counts follow.
  let reading = $state(false);

  async function markRead() {
    reading = true;
    againProblems = [];
    const refused = await attempt(() => send('POST', `/runs/${run.id}/read`));
    if (refused !== null) {
      againProblems = [refused];
    } else {
      await invalidateAll();
    }

    reading = false;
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

{#snippet stopAction()}
  <div class="actions" id="stop-run">
    <button class="button destructive" type="button" id="stop-run-button" onclick={() => confirmStop?.showModal()}>Stop run</button>
    <span class="hint">{run.status === 'Planned' ? 'The run will not start.' : 'The agent is cancelled where it is.'} It can be run again afterwards.</span>
  </div>
{/snippet}

{#if !detail.ended}
  <dialog class="confirm" bind:this={confirmStop} aria-labelledby="stop-heading" aria-describedby="stop-text">
    <h2 id="stop-heading">Stop run {run.id}?</h2>
    <p id="stop-text">
      {run.status === 'Planned'
        ? `The run of ${run.ticketKey} will not start.`
        : `The run of ${run.ticketKey} is cancelled where it is. What it has done so far is lost; a branch it already pushed stays.`}
    </p>
    {#if stopProblem}
      <p class="field-problem" id="stop-problem" role="alert">{stopProblem}</p>
    {/if}
    <div class="actions">
      <button class="button destructive" type="button" id="confirm-stop" disabled={stopping} onclick={stopRun}>{stopping ? 'Stopping…' : 'Stop run'}</button>
      <button class="button quiet" type="button" onclick={() => confirmStop?.close()}>Keep it running</button>
    </div>
  </dialog>
{/if}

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
    {@render stopAction()}
  </section>

  <section aria-labelledby="live-trajectory-heading">
    <h2 id="live-trajectory-heading">Trajectory so far</h2>
    {#if progress.trajectory.length > 0}
      <div class="run-text">
        <p class="detail">
          {progress.trajectory.length < progress.trajectoryLines ? `The last ${progress.trajectory.length} of ${progress.trajectoryLines} entries` : `${progress.trajectoryLines} ${progress.trajectoryLines === 1 ? 'entry' : 'entries'}`}, oldest first.
        </p>
        <Trajectory id="live-trajectory" lines={progress.trajectory} live />
      </div>
    {:else}
      <p class="empty"><Icon name="info" /><span>{fromBuildAgent ? "The build agent sends the agent's trajectory when the build ends." : 'The agent has written nothing yet.'}</span></p>
    {/if}
  </section>
{:else if !detail.ended}
  <p class="empty" id="not-ended">
    <Icon name="info" /><span>{run.status === 'Planned'
        ? detail.waits
          ? `The run has not started. ${detail.waits} This page follows it once it starts.`
          : 'The run has not started: it is waiting for a free slot. This page follows it once it starts.'
        : "The run is running, but this factory has no progress of it: the backend restarted while it ran. This page shows what it did once it ends."}</span>
  </p>
  {@render stopAction()}
{:else}
  <section aria-labelledby="outcome-heading">
    <h2 id="outcome-heading">How it stopped</h2>
    <div class="table-wrap">
      <table class="table keyed" id="outcome">
        <tbody>
          <tr><th>Stopped</th><td>{row.stopReason ? sentenceCase(row.stopReason) : '–'}{row.failureCategory ? ` · cause: ${row.failureCategory}` : ''}</td></tr>
          <tr><th>Summary</th><td id="summary">{#if detail.summary}<div class="markdown-body run-summary"><MarkdownBlocks blocks={parseMarkdown(detail.summary)} /></div>{:else}–{/if}</td></tr>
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
          {#if detail.mutation !== null}
            <tr><th>Mutation testing</th><td id="mutation">{row.mutantsCounted ? mutationScore(row) : sentenceCase(detail.mutation)}</td></tr>
          {/if}
          <tr>
            <th>Published</th>
            <td>
              {#if row.pullRequestId !== null}
                <a href={pageHref(`review/${row.pullRequestId}`, base())}>Pull request #{row.pullRequestId}</a>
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
    {#if canRunAgain || detail.reportUnread}
      <div class="run-again" id="run-again">
        {#if againProblems.length > 0}
          <ul class="problems" role="alert">
            {#each againProblems as text, i (i)}
              <li>{text}</li>
            {/each}
          </ul>
        {/if}
        <div class="actions">
          {#if canRunAgain}
            <button class="button primary" id="run-again-button" disabled={again || reading} onclick={runAgain}>{again ? 'Starting…' : 'Run again'}</button>
          {/if}
          {#if detail.reportUnread}
            <!-- REQ-016 AC7: the report leaves Needs you once a person has read it. -->
            <button class="button" id="mark-read-button" disabled={again || reading} onclick={markRead}>{reading ? 'Marking…' : 'Mark as read'}</button>
          {/if}
          <span class="hint">
            {#if canRunAgain}A new run of {run.ticketKey} with {run.runType} <span class="mono">{run.promptVersion}</span> on {run.executor}, from the start.{/if}
            {#if detail.reportUnread}{canRunAgain ? ' Either one' : 'Marking it as read'} takes the report off Needs you.{/if}
          </span>
        </div>
      </div>
    {/if}
  </section>

  {#if row.guardFindings.length > 0 || row.scenarioFailures.length > 0 || row.unplannedFiles.length > 0 || row.mutationFlag || detail.survivors.length > 0}
    <section aria-labelledby="checks-heading">
      <h2 id="checks-heading">Checks</h2>
      <ul class="panel run-list" id="checks">
        {#each row.guardFindings as finding, i (i)}
          <li class="missing">Patch guard: {finding}</li>
        {/each}
        {#each row.scenarioFailures as failure, i (i)}
          <li class="missing">Hidden scenario failed: {failure}</li>
        {/each}
        {#if row.mutationFlag}
          <li class="missing" id="mutation-flag">{row.mutationFlag}</li>
        {/if}
        {#each detail.survivors as survivor, i (i)}
          <li>Mutation testing: <span class="mono">{survivor}</span></li>
        {/each}
        {#if row.unplannedFiles.length > 0}
          <li>{sentenceCase(outsidePlan(row))}: {#each row.unplannedFiles as file, i (file)}{#if i > 0},{' '}{/if}<span class="mono">{file}</span>{/each}</li>
        {/if}
      </ul>
    </section>
  {/if}

  <!-- REQ-j3p3 AC6: after "Checks", or after "How it stopped" when the run has no checks. -->
  {#if detail.evidence}
    <EvidenceSection runId={run.id} evidence={detail.evidence} />
  {/if}

  {#if (detail.criticRounds ?? []).length > 0}
    <!-- REQ-mj26 AC9: the critics before the pull request, and what they left to a person. -->
    <section aria-labelledby="critics-heading">
      <h2 id="critics-heading">Critic rounds</h2>
      <ol class="panel run-list" id="critic-rounds">
        {#each detail.criticRounds ?? [] as round, i (i)}
          <li>
            {roundLine(round)}
            {#each round.agentNotes as note, n (n)}
              <span class="detail critic-note">The agent: {note}</span>
            {/each}
          </li>
        {/each}
      </ol>
      {#if (detail.escalations ?? []).length > 0}
        <ul class="panel run-list" id="escalations">
          {#each detail.escalations ?? [] as escalation, i (i)}
            <li class="missing">{escalationLine(escalation)}</li>
          {/each}
        </ul>
      {/if}
    </section>
  {/if}

  {#if detail.openQuestions.length > 0}
    <section aria-labelledby="questions-heading">
      <h2 id="questions-heading">Open questions</h2>
      <ul class="panel run-list" id="open-questions">
        {#each detail.openQuestions as question, i (i)}
          <li class="markdown-body"><MarkdownInline inlines={parseInline(question)} /></li>
        {/each}
      </ul>
    </section>
  {/if}

  <section aria-labelledby="steps-heading">
    <h2 id="steps-heading">Steps taken</h2>
    {#if detail.stepsTaken.length > 0}
      <ol class="panel run-list" id="steps">
        {#each detail.stepsTaken as step, i (i)}
          <li class="markdown-body"><MarkdownInline inlines={parseInline(step)} /></li>
        {/each}
      </ol>
    {:else}
      <p class="empty"><Icon name="info" /><span>The run report lists no steps. The trajectory below shows what the agent did.</span></p>
    {/if}
  </section>

  <section aria-labelledby="tests-heading">
    {#if detail.testOutput}
      <details class="section-fold" open={testsOpen}>
        <summary><h2 id="tests-heading">Tests</h2><span class="detail">{testResult(row)}</span></summary>
        <div class="run-text">
          <p class="detail">{#if detail.testCommand}<span class="mono">{detail.testCommand}</span>{', '}{/if}{row.verified ? 'run by the verification on a clean checkout' : "the executor's own run"}; the end of its output:</p>
          <TestOutput id="test-output" text={detail.testOutput} />
        </div>
      </details>
    {:else}
      <h2 id="tests-heading">Tests</h2>
      <p class="empty"><Icon name="info" /><span>No test output: the tests did not run.</span></p>
    {/if}
  </section>

  <section aria-labelledby="patch-heading">
    <h2 id="patch-heading">Patch</h2>
    {#if detail.patch}
      <PatchView id="patch" patch={detail.patch} />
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
        <Trajectory id="trajectory" lines={detail.trajectory} />
      </div>
    {:else}
      <p class="empty"><Icon name="info" /><span>{detail.evidence && removedOn(detail.evidence) ? `The trajectory was removed with the run's files on ${removedOn(detail.evidence)}.` : 'No trajectory was recorded for this run.'}</span></p>
    {/if}
  </section>
{/if}

{#if !detail.ended && detail.evidence}
  <!-- REQ-j3p3 AC11: the bundle is written when the run ends. -->
  <EvidenceSection runId={run.id} evidence={detail.evidence} />
{/if}
