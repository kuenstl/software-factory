<script lang="ts">
  import { invalidateAll } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import Icon from '#lib/components/Icon.svelte';
  import { lines, refinementLabel, REFINEMENT_STEPS, stepDone, stepName } from '#lib/format.ts';
  import type { Refinement, ReplyResponse } from '#lib/types.ts';
  import { untrack } from 'svelte';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const ticket = $derived(data.view.ticket);

  let refinement = $state<Refinement | null>(null);
  let answer = $state('');
  let spec = $state('');
  let impactFiles = $state('');
  let subTasks = $state<string[]>([]);
  let problem = $state<string | null>(null);
  let busy = $state(false);

  // The page's own copy of the refinement and its fields; a new load (another ticket, a write) replaces it.
  // A live update that leaves this refinement as it was keeps what is being typed (REQ-030 AC6).
  let shown: string | undefined;
  $effect.pre(() => {
    const loaded = data.view.refinement;
    const json = JSON.stringify([data.view.ticket.key, loaded]);
    if (json !== shown) {
      shown = json;
      untrack(() => show(loaded));
    }
  });

  const ready = $derived(refinement?.definitionOfReady.every((c) => c.met) ?? false);
  const approved = $derived(refinement?.state === 'Approved');

  function show(next: Refinement | null) {
    refinement = next;
    problem = null;
    answer = next?.suggestion ?? '';
    spec = next?.spec ?? '';
    impactFiles = next?.impactFiles.join('\n') ?? '';
    subTasks = next?.subTasks.map((s) => s.summary) ?? [];
  }

  /** Runs a write; reloads the page and the navigation counts when it was done, else shows why not. */
  async function write(action: () => Promise<unknown>) {
    busy = true;
    problem = null;
    const refused = await attempt(action);
    if (refused === null) {
      await invalidateAll();
    }

    problem = refused;
    busy = false;
  }

  const id = () => refinement!.id;
  const start = () => write(() => send('POST', `/refinements/${encodeURIComponent(ticket.key)}/start`));
  const restart = () => write(() => send('POST', `/refinements/${id()}/restart`));

  function draft() {
    const current = refinement!;
    return {
      spec,
      impactFiles: lines(impactFiles),
      subTasks: subTasks.map((summary, i) => ({ summary, description: current.subTasks[i]?.description ?? '' }))
    };
  }

  const save = () => write(() => send('PUT', `/refinements/${id()}/draft`, draft()));
  const approve = () =>
    write(async () => {
      await send('PUT', `/refinements/${id()}/draft`, draft());
      await send('POST', `/refinements/${id()}/approve`);
    });

  async function reply(event: SubmitEvent) {
    event.preventDefault();
    // Kept before sending: the refusal is saved, and its live update may replace the answer before
    // the reply comes back (REQ-030 AC6).
    const typed = answer;
    busy = true;
    problem = null;
    let response: ReplyResponse | undefined;
    const refused = await attempt(async () => (response = await send<ReplyResponse>('POST', `/refinements/${id()}/reply`, { answer: typed })));
    busy = false;
    if (refused !== null || !response) {
      problem = refused;
      return;
    }

    if (response.accepted) {
      await invalidateAll();
      return;
    }

    // A refused answer keeps what was typed for an example, else offers the agent's suggestion again.
    // The refusal is saved too: its live update must not replace what this shows (REQ-030 AC6).
    shown = JSON.stringify([ticket.key, response.refinement]);
    show(response.refinement);
    problem = response.problem;
    answer = response.refinement.step === 'Examples' ? typed : response.refinement.suggestion;
  }
</script>

<svelte:head><title>Refine {ticket.key} · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Refine <span class="mono">{ticket.key}</span></h1>
    <span class="tally">{refinementLabel(refinement?.state ?? null)}</span>
  </div>
  <p class="lead">{ticket.summary}</p>
</header>

{#if refinement === null}
  <section class="panel ticket" aria-labelledby="ticket-heading">
    <h2 id="ticket-heading" class="sr-only">Ticket</h2>
    <p class="ticket-text">{ticket.description}</p>
    {#if ticket.acceptanceCriteria.length > 0}
      <ul class="criteria">
        {#each ticket.acceptanceCriteria as criterion, i (i)}
          <li>{criterion}</li>
        {/each}
      </ul>
    {/if}
    {#if problem}
      <p class="field-problem" role="alert">{problem}</p>
    {/if}
    <div class="actions">
      <button class="button primary" id="start" disabled={busy} onclick={start}>Start refinement</button>
    </div>
  </section>
{:else}
  <ol class="steps" aria-label="Steps">
    {#each REFINEMENT_STEPS as step (step)}
      {@const current = refinement.step === step}
      <li class="state" class:filled={stepDone(refinement.step, step)} class:current aria-current={current ? 'step' : undefined}>{stepName(step)}</li>
    {/each}
  </ol>

  <section class="chat panel" aria-label="Conversation">
    <ol class="messages" id="messages">
      {#each refinement.messages as message, i (i)}
        <li class="message {message.from === 'Agent' ? 'agent' : 'you'}">
          <span class="author">{message.from === 'Agent' ? 'Agent' : 'You'}</span>
          <p>{message.text}</p>
        </li>
      {/each}
    </ol>

    {#if refinement.state === 'Grilling'}
      <form class="composer" onsubmit={reply}>
        <label for="answer">Your answer{refinement.currentRule ? ` for “${refinement.currentRule}”` : ''}</label>
        <textarea id="answer" rows={['Rules', 'Examples', 'Plan'].includes(refinement.step) ? 4 : 2} bind:value={answer}></textarea>
        {#if problem}
          <p class="field-problem" role="alert">{problem}</p>
        {/if}
        <div class="actions">
          <button class="button primary" type="submit" id="send" disabled={busy}>Send</button>
          <button class="button quiet" type="button" disabled={busy} onclick={restart}>Start over</button>
        </div>
      </form>
    {/if}
  </section>

  {#if refinement.state !== 'Grilling'}
    <section class="draft" aria-labelledby="draft-heading">
      <div class="section-head">
        <h2 id="draft-heading">{approved ? 'Approved spec' : 'Draft'}</h2>
        {#if approved}
          <span class="state filled">Approved by {refinement.approvedBy}</span>
        {/if}
      </div>

      {#if approved}
        <p class="notice">
          <Icon name="check" />
          <span><strong>Written to Jira:</strong> the spec as a comment on {refinement.ticketKey} and one sub-task per rule. The hidden scenarios stay in the orchestrator.</span>
        </p>
      {:else}
        <ul class="ready panel" aria-label="Definition of Ready" id="ready">
          {#each refinement.definitionOfReady as check (check.label)}
            <li class="state" class:filled={check.met} class:bad={!check.met}>{check.label}</li>
          {/each}
        </ul>
      {/if}

      <div class="panel form">
        <label for="spec">Spec</label>
        <textarea id="spec" rows="16" class="mono" bind:value={spec} disabled={approved}></textarea>

        <label for="impact">Impact files, one per line</label>
        <textarea id="impact" rows="3" class="mono" bind:value={impactFiles} disabled={approved}></textarea>

        <fieldset>
          <legend>Sub-tasks, one per rule</legend>
          {#each subTasks as _, i (i)}
            <input id="subtask-{i}" aria-label="Sub-task {i + 1}" bind:value={subTasks[i]} disabled={approved} />
          {/each}
        </fieldset>

        {#if problem}
          <p class="field-problem" role="alert">{problem}</p>
        {/if}

        {#if !approved}
          <div class="actions">
            <button class="button primary" id="approve" disabled={!ready || busy} onclick={approve}>Approve and write to Jira</button>
            <button class="button quiet" id="save" disabled={busy} onclick={save}>Save draft</button>
            <button class="button quiet" disabled={busy} onclick={restart}>Start over</button>
          </div>
        {/if}
      </div>

      <details class="panel scenarios">
        <summary>Hidden scenarios ({refinement.hiddenScenarios.length}), never sent to Jira or an agent</summary>
        {#each refinement.hiddenScenarios as scenario (scenario.fileName)}
          <h3 class="mono">{scenario.fileName}</h3>
          <pre>{scenario.content}</pre>
        {/each}
      </details>
    </section>
  {/if}
{/if}
