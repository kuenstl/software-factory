<!--
  The refinement of a ticket (REQ-002) or of a new feature without one (REQ-037): the conversation,
  its context, and the draft. Used by /refinement/[key] and /refinement/new/[id].
-->
<script lang="ts">
  import { afterNavigate, invalidateAll } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import { CONTEXT_FILE_TYPES, characterCount, issueKindOf, readContextFile } from '#lib/context.ts';
  import FactoryMark from '#lib/components/FactoryMark.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import { lines, refinementLabel, REFINEMENT_STEPS, stepDone, stepName } from '#lib/format.ts';
  import type { ContextItem, Refinement, RefinementView, ReplyResponse } from '#lib/types.ts';
  import { base } from '#lib/paths.ts';
  import { tick, untrack } from 'svelte';

  let { view }: { view: RefinementView } = $props();
  const ticket = $derived(view.ticket);
  /** A new feature without its Jira issue yet (REQ-037 AC7). */
  const newFeature = $derived(view.refinement?.newFeature ?? false);
  /** How the page names what is refined: the ticket key, or the new feature. */
  const subject = $derived(ticket.key !== '' ? ticket.key : 'this new feature');

  let refinement = $state<Refinement | null>(null);
  let answer = $state('');
  let spec = $state('');
  let impactFiles = $state('');
  let subTasks = $state<string[]>([]);
  let problem = $state<string | null>(null);
  let busy = $state(false);
  /** The answer on its way to the agent, shown in the conversation until the reply is there (REQ-002 AC14). */
  let pending = $state<string | null>(null);
  let answerBox = $state<HTMLTextAreaElement>();
  let confirmRestart = $state<HTMLDialogElement>();
  /** The Jira key or GitHub issue typed into the context form (REQ-037). */
  let reference = $state('');
  let contextProblem = $state<string | null>(null);
  /** What is being added, shown while the orchestrator reads it and the agent asks again. */
  let adding = $state<string | null>(null);
  let fileInput = $state<HTMLInputElement>();

  // The page's own copy of the refinement and its fields; a new load (another ticket, a write) replaces it.
  // A live update that leaves this refinement as it was keeps what is being typed (REQ-030 AC6).
  let shown: string | undefined;
  $effect.pre(() => {
    const loaded = view.refinement;
    const json = JSON.stringify([view.ticket.key, loaded]);
    if (json !== shown) {
      shown = json;
      untrack(() => show(loaded));
    }
  });

  const ready = $derived(refinement?.definitionOfReady.every((c) => c.met) ?? false);
  const approved = $derived(refinement?.state === 'Approved');
  const suggested = $derived(refinement !== null && refinement.suggestion !== '' && answer === refinement.suggestion);
  const canSend = $derived(!busy && answer.trim() !== '');
  const lastAgentText = $derived(refinement?.messages.findLast((m) => m.from === 'Agent')?.text ?? '');
  // A refusal the agent explained in its last turn is not said twice (REQ-002 AC14).
  const explained = $derived(problem !== null && lastAgentText.includes(problem));

  /** Brings the newest turn into view (REQ-002 AC13). */
  function showNewest(smooth: boolean) {
    const items = document.querySelectorAll('.thread .message');
    const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    items[items.length - 1]?.scrollIntoView({ block: 'nearest', behavior: smooth && !reduce ? 'smooth' : 'auto' });
  }

  // Opening the page shows the newest turn: after the router has set the scroll position.
  afterNavigate(() => showNewest(false));

  // A turn added while the page is open slides into view.
  let turns = -1;
  $effect(() => {
    const count = (refinement?.messages.length ?? 0) + (pending === null ? 0 : 1);
    const grew = turns !== -1 && count > turns;
    turns = count;
    if (grew) {
      tick().then(() => showNewest(true));
    }
  });

  // The answer box grows with its text; where CSS cannot size it (field-sizing), this does.
  const sizedByCss = typeof CSS !== 'undefined' && CSS.supports('field-sizing', 'content');
  $effect(() => {
    void answer;
    const box = answerBox;
    if (box && !sizedByCss) {
      box.style.height = 'auto';
      box.style.height = `${box.scrollHeight}px`;
    }
  });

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
  const referenceKind = $derived(issueKindOf(reference));

  /** Adds one item of context; the API reads the issue, and the agent asks the current step again (REQ-037 AC4). */
  async function addContext(label: string, body: { kind: string; reference: string; content?: string; data?: string }) {
    busy = true;
    adding = label;
    contextProblem = null;
    const refused = await attempt(() => send('POST', `/refinements/${id()}/context`, body));
    if (refused === null) {
      await invalidateAll();
    }

    contextProblem = refused;
    adding = null;
    busy = false;
    return refused === null;
  }

  async function addIssue(event: SubmitEvent) {
    event.preventDefault();
    const kind = referenceKind;
    if (kind === null || busy) {
      contextProblem = 'Type a Jira key such as ACME-103, a GitHub issue such as owner/repo#12, or a GitHub issue link.';
      return;
    }

    if (await addContext(reference.trim(), { kind, reference: reference.trim() })) {
      reference = '';
    }
  }

  async function addFiles(event: Event) {
    const input = event.currentTarget as HTMLInputElement;
    const files = [...(input.files ?? [])];
    input.value = '';
    for (const file of files) {
      const read = await readContextFile(file);
      if ('problem' in read) {
        contextProblem = read.problem;
        return;
      }

      const body = 'data' in read ? { kind: 'File', reference: read.name, data: read.data } : { kind: 'File', reference: read.name, content: read.content };
      if (!(await addContext(read.name, body))) {
        return;
      }
    }
  }

  async function removeContext(item: ContextItem) {
    busy = true;
    contextProblem = await attempt(() =>
      send('DELETE', `/refinements/${id()}/context?kind=${item.kind}&reference=${encodeURIComponent(item.reference)}`)
    );
    if (contextProblem === null) {
      await invalidateAll();
    }

    busy = false;
  }

  const start = () => write(() => send('POST', `/refinements/${encodeURIComponent(ticket.key)}/start`));
  const askRestart = () => confirmRestart?.showModal();
  function restart() {
    confirmRestart?.close();
    return write(() => send('POST', `/refinements/${id()}/restart`));
  }

  /** Enter sends, Shift+Enter starts a new line; a touch keyboard's Enter always starts a new line (REQ-002 AC14). */
  function keydown(event: KeyboardEvent) {
    if (event.key !== 'Enter' || event.shiftKey || event.isComposing || window.matchMedia('(pointer: coarse)').matches) {
      return;
    }

    event.preventDefault();
    if (canSend) {
      (event.currentTarget as HTMLTextAreaElement).form?.requestSubmit();
    }
  }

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
    if (!canSend) {
      return;
    }

    busy = true;
    problem = null;
    pending = typed;
    let response: ReplyResponse | undefined;
    const refused = await attempt(async () => (response = await send<ReplyResponse>('POST', `/refinements/${id()}/reply`, { answer: typed })));
    if (refused !== null || !response) {
      pending = null;
      busy = false;
      problem = refused;
      return;
    }

    if (response.accepted) {
      await invalidateAll();
      pending = null;
      busy = false;
      answerBox?.focus();
      return;
    }

    pending = null;
    busy = false;

    // A refused answer keeps what was typed for an example, else offers the agent's suggestion again.
    // The refusal is saved too: its live update must not replace what this shows (REQ-030 AC6).
    shown = JSON.stringify([ticket.key, response.refinement]);
    show(response.refinement);
    problem = response.problem;
    answer = response.refinement.step === 'Examples' ? typed : response.refinement.suggestion;
  }
</script>

<svelte:head><title>{ticket.key !== '' ? `Refine ${ticket.key}` : 'New feature'} · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    {#if ticket.key !== ''}
      <h1>Refine <span class="mono">{ticket.key}</span></h1>
    {:else}
      <h1>New feature</h1>
    {/if}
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
  <div class="chat-bar">
    <ol class="steps" aria-label="Steps">
      {#each REFINEMENT_STEPS as step (step)}
        {@const current = refinement.step === step}
        <li class="state" class:filled={stepDone(refinement.step, step)} class:current aria-current={current ? 'step' : undefined}>{stepName(step)}</li>
      {/each}
    </ol>
    {#if !approved}
      <button class="button quiet" type="button" disabled={busy} onclick={askRestart}>Start over</button>
    {/if}
  </div>

  <section class="context" aria-labelledby="context-heading">
    <div class="section-head">
      <h2 id="context-heading">Context</h2>
      <span class="tally">{refinement.context.length === 1 ? '1 item' : `${refinement.context.length} items`}</span>
    </div>
    {#if refinement.context.length > 0}
      <ul class="panel context-list" id="context">
        {#each refinement.context as item (item.kind + item.reference)}
          <li>
            <span class="context-kind">{item.kind === 'File' ? 'File' : item.kind === 'JiraIssue' ? 'Jira' : 'GitHub'}</span>
            <span class="context-text">
              <span class="mono">{item.reference}</span>
              {#if item.kind !== 'File'}<span class="context-title">{item.title}</span>{/if}
              <span class="context-size">{characterCount(item.characters)}{item.truncated ? ', cut at the limit' : ''}</span>
            </span>
            {#if !approved}
              <button class="button quiet" type="button" disabled={busy} aria-label="Remove {item.label}" onclick={() => removeContext(item)}>Remove</button>
            {/if}
          </li>
        {/each}
      </ul>
    {:else if !approved}
      <p class="context-hint">Give the agent more to go by: notes or a design as a text, PDF or Word file, a related Jira issue, a GitHub issue.</p>
    {/if}
    {#if !approved}
      <form class="context-add" onsubmit={addIssue}>
        <label for="context-reference">Add a Jira or GitHub issue</label>
        <div class="context-row">
          <input id="context-reference" bind:value={reference} placeholder="ACME-103, owner/repo#12 or an issue link" autocomplete="off" disabled={busy} />
          <button class="button" type="submit" id="add-issue" disabled={busy || reference.trim() === ''}>Add issue</button>
          <input class="sr-only" type="file" id="context-file" multiple accept={CONTEXT_FILE_TYPES} bind:this={fileInput} onchange={addFiles} tabindex="-1" aria-hidden="true" />
          <button class="button quiet attach" type="button" id="add-file" disabled={busy} onclick={() => fileInput?.click()}><Icon name="paperclip" /> Add file</button>
        </div>
        {#if adding}
          <p class="context-hint" role="status">Adding {adding}{refinement.state === 'Grilling' ? '; the agent asks again with it' : ''}…</p>
        {/if}
        {#if contextProblem}
          <p class="field-problem" role="alert">{contextProblem}</p>
        {/if}
      </form>
    {/if}
  </section>

  <section class="chat" aria-labelledby="conversation-heading">
    <h2 id="conversation-heading" class="sr-only">Conversation</h2>
    <div class="thread" role="log" aria-label="Conversation">
      <ol class="messages" id="messages">
        {#each refinement.messages as message, i (i)}
          {@const agent = message.from === 'Agent'}
          <li class="message {agent ? 'agent' : 'you'}">
            {#if agent}<span class="avatar" aria-hidden="true"><FactoryMark /></span>{/if}
            <span class="sr-only">{agent ? 'Agent' : 'You'}:</span>
            <p>{message.text}</p>
          </li>
        {/each}
      </ol>
      {#if pending !== null}
        <div class="pending" id="pending">
          <div class="message you"><span class="sr-only">You:</span><p>{pending}</p></div>
          <div class="message agent thinking" role="status">
            <span class="avatar" aria-hidden="true"><FactoryMark /></span>
            <p>Thinking<span class="dots" aria-hidden="true"><span>.</span><span>.</span><span>.</span></span></p>
          </div>
        </div>
      {/if}
    </div>

    {#if refinement.state === 'Grilling'}
      <form class="composer" onsubmit={reply}>
        <div class="composer-head">
          <label for="answer">{refinement.currentRule ? `Your answer for “${refinement.currentRule}”` : 'Your answer'}</label>
          {#if suggested}
            <span class="suggested" id="suggested" title="Send it as it is, edit it or replace it">Suggested by the agent</span>
          {/if}
        </div>
        <div class="composer-box">
          <textarea
            id="answer"
            rows="1"
            bind:this={answerBox}
            bind:value={answer}
            onkeydown={keydown}
            aria-describedby="composer-hint"
          ></textarea>
          <button class="send" type="submit" id="send" aria-label="Send" title="Send" disabled={!canSend}><Icon name="arrow-up" /></button>
        </div>
        {#if problem}
          <p class="field-problem" role="alert">{explained ? 'Not sent: see the agent’s reply above.' : problem}</p>
        {/if}
        <p class="composer-hint" id="composer-hint">Enter to send, Shift+Enter for a new line</p>
      </form>
    {/if}
  </section>

  <dialog class="confirm" bind:this={confirmRestart} aria-labelledby="restart-heading">
    <h2 id="restart-heading">Start over?</h2>
    <p>The conversation and the draft of {subject} are cleared, and the agent asks again from the first step. The context stays.</p>
    <div class="actions">
      <button class="button primary" type="button" onclick={restart}>Start over</button>
      <button class="button quiet" type="button" onclick={() => confirmRestart?.close()}>Keep the conversation</button>
    </div>
  </dialog>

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
          {#if refinement.newFeature}
            <span
              ><strong>Written to Jira:</strong> the new issue <a class="mono" href="{base()}/refinement/{encodeURIComponent(refinement.ticketKey)}">{refinement.ticketKey}</a>, the spec as a
              comment on it and one sub-task per rule. The hidden scenarios stay in the orchestrator.</span
            >
          {:else}
            <span><strong>Written to Jira:</strong> the spec as a comment on {refinement.ticketKey} and one sub-task per rule. The hidden scenarios stay in the orchestrator.</span>
          {/if}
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
            <button class="button primary" id="approve" disabled={!ready || busy} onclick={approve}
              >{newFeature ? 'Approve and create in Jira' : 'Approve and write to Jira'}</button
            >
            <button class="button quiet" id="save" disabled={busy} onclick={save}>Save draft</button>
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
