<script lang="ts">
  import { afterNavigate, invalidateAll } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import FactoryMark from '#lib/components/FactoryMark.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import { lines, refinementLabel, REFINEMENT_STEPS, stepDone, stepName } from '#lib/format.ts';
  import type { Refinement, ReplyResponse } from '#lib/types.ts';

  type Choice = 'yes' | 'other' | 'open';
  import { tick, untrack } from 'svelte';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const ticket = $derived(data.view.ticket);

  let refinement = $state<Refinement | null>(null);
  let answer = $state('');
  let spec = $state('');
  let impactFiles = $state('');
  let subTasks = $state<string[]>([]);
  /** The developer's choice for each question of the open round, by its position (REQ-002 AC16). */
  let choices = $state<Record<number, Choice>>({});
  /** The text of each "Other" answer in the open round, by its position. */
  let others = $state<Record<number, string>>({});
  /** What the developer types for each open question in the draft, by its index (REQ-002 AC20). */
  let resolutions = $state<Record<number, string>>({});
  let problem = $state<string | null>(null);
  let busy = $state(false);
  /** The answer on its way to the agent, shown in the conversation until the reply is there (REQ-002 AC14). */
  let pending = $state<string | null>(null);
  let answerBox = $state<HTMLTextAreaElement>();
  let confirmRestart = $state<HTMLDialogElement>();

  // The page's own copy of the refinement and its fields; a new load (another ticket, a write) replaces it.
  // A live update that leaves this refinement as it was keeps what is being typed (REQ-030 AC6).
  let shown: string | undefined;
  let shownRound = '[]';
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
  const suggested = $derived(refinement !== null && refinement.suggestion !== '' && answer === refinement.suggestion);
  const canSend = $derived(!busy && answer.trim() !== '');
  const grilling = $derived((refinement?.round.length ?? 0) > 0);
  const decisions = $derived(refinement?.clarifications.filter((c) => c.answer.trim() !== '') ?? []);
  /** Every question of the round has a choice, and every "Other" has text (REQ-002 AC16). */
  const roundComplete = $derived(
    refinement !== null &&
      refinement.round.every((_, i) => choices[i] === 'yes' || choices[i] === 'open' || (choices[i] === 'other' && (others[i] ?? '').trim() !== ''))
  );
  const canSendRound = $derived(!busy && grilling && roundComplete);
  const openQuestions = $derived(refinement?.clarifications.filter((c) => c.answer.trim() === '') ?? []);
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
    const round = JSON.stringify(next?.round ?? []);
    if (round !== shownRound) {
      shownRound = round;
      choices = {};
      others = {};
    }

    // Answers typed but not sent yet stay while their question is still open.
    const open = new Set(next?.clarifications.filter((c) => c.answer.trim() === '').map((c) => c.index) ?? []);
    resolutions = Object.fromEntries(Object.entries(resolutions).filter(([index]) => open.has(Number(index))));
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

  /** Ends the grilling of this step; the open round becomes open questions (REQ-002 AC19). */
  const moveOn = () => write(() => send('POST', `/refinements/${id()}/move-on`));

  /** Answers an open question; the draft is saved first, so edits to the spec stay (REQ-002 AC20). */
  const resolve = (index: number, text: string) =>
    write(async () => {
      await send('PUT', `/refinements/${id()}/draft`, draft());
      await send('PUT', `/refinements/${id()}/open-questions/${index}`, { answer: text });
    });

  const save = () => write(() => send('PUT', `/refinements/${id()}/draft`, draft()));
  const approve = () =>
    write(async () => {
      await send('PUT', `/refinements/${id()}/draft`, draft());
      await send('POST', `/refinements/${id()}/approve`);
    });

  /** The round's choices as the numbered lines the API reads; questions left open are left out (REQ-002 AC17). */
  function roundAnswer(): string {
    return refinement!.round
      .map((_, i) => (choices[i] === 'yes' ? `${i + 1}. yes` : choices[i] === 'other' ? `${i + 1}. ${others[i].trim()}` : ''))
      .filter((line) => line !== '')
      .join('\n');
  }

  async function answerRound(event: SubmitEvent) {
    event.preventDefault();
    if (!canSendRound) {
      return;
    }

    // Every question left open is the same as moving on (REQ-002 AC16).
    const text = roundAnswer();
    return text === '' ? moveOn() : sendAnswer(text);
  }

  async function reply(event: SubmitEvent) {
    event.preventDefault();
    if (!canSend) {
      return;
    }

    return sendAnswer(answer);
  }

  // Kept before sending: the refusal is saved, and its live update may replace the answer before
  // the reply comes back (REQ-030 AC6).
  async function sendAnswer(typed: string) {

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

<svelte:head><title>Refine {ticket.key} · Software Factory</title></svelte:head>

<!-- While the agent asks, the page fills the window: the head stays on top, the answer box at the bottom (REQ-002 AC13). -->
<div class="refine" class:chat-page={refinement?.state === 'Grilling'}>
  <div class="chat-head">
    <header class="page-head">
      <div class="page-title">
        <h1>Refine <span class="mono">{ticket.key}</span></h1>
        <span class="tally">{refinementLabel(refinement?.state ?? null)}</span>
      </div>
      <p class="lead">{ticket.summary}</p>
    </header>

    {#if refinement !== null}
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
    {/if}
  </div>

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
    <section class="chat" aria-labelledby="conversation-heading">
      <h2 id="conversation-heading" class="sr-only">Conversation</h2>
      <div class="thread" role="log" aria-label="Conversation">
        <ol class="messages" id="messages">
          {#each refinement.messages as message, i (i)}
            {@const agent = message.from === 'Agent'}
            <!-- The open round's questions are listed below with their choices; here only its first line. -->
            {@const text = grilling && i === refinement.messages.length - 1 ? message.text.split('\n')[0] : message.text}
            <li class="message {agent ? 'agent' : 'you'}">
              {#if agent}<span class="avatar" aria-hidden="true"><FactoryMark /></span>{/if}
              <span class="sr-only">{agent ? 'Agent' : 'You'}:</span>
              <p>{text}</p>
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

      {#if grilling}
        <form class="composer round" onsubmit={answerRound} aria-labelledby="round-heading">
          <h3 id="round-heading" class="round-heading">Your answers</h3>
          <ol class="round-questions" id="round">
            {#each refinement.round as q, i (i)}
              <li>
                <fieldset>
                  <legend><span class="round-title">{q.title}</span>: {q.question}</legend>
                  {#if q.recommendation}
                    <p class="hint">Recommended: {q.recommendation}</p>
                  {/if}
                  <div class="choices">
                    {#if q.recommendation}
                      <label class="choice"><input type="radio" name="round-{i}" value="yes" bind:group={choices[i]} disabled={busy} /> Yes</label>
                    {/if}
                    <label class="choice"><input type="radio" name="round-{i}" value="other" bind:group={choices[i]} disabled={busy} /> Other</label>
                    <label class="choice"><input type="radio" name="round-{i}" value="open" bind:group={choices[i]} disabled={busy} /> Leave open</label>
                  </div>
                  {#if choices[i] === 'other'}
                    <input class="other-answer" id="other-{i}" aria-label="Your answer to {q.title}" placeholder="Your answer" bind:value={others[i]} disabled={busy} />
                  {/if}
                </fieldset>
              </li>
            {/each}
          </ol>
          {#if problem}
            <p class="field-problem" role="alert">{explained ? 'Not sent: see the agent’s reply above.' : problem}</p>
          {/if}
          <div class="round-actions">
            <button class="button primary" type="submit" id="send-round" disabled={!canSendRound}>Send answers</button>
            <button class="button quiet" type="button" id="move-on" disabled={busy} onclick={moveOn} aria-describedby="move-on-hint">Move on</button>
            <p class="hint" id="move-on-hint">Moving on keeps the questions open; you answer them in the draft before approval.</p>
          </div>
        </form>
      {:else if refinement.state === 'Grilling'}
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
      <p>The conversation and the draft of {ticket.key} are cleared, and the agent asks again from the first step.</p>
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
            <span><strong>Written to Jira:</strong> the spec as a comment on {refinement.ticketKey} and one sub-task per rule. The hidden scenarios stay in the orchestrator.</span>
          </p>
        {:else}
          <ul class="ready panel" aria-label="Definition of Ready" id="ready">
            {#each refinement.definitionOfReady as check (check.label)}
              <li class="state" class:filled={check.met} class:bad={!check.met}>{check.label}</li>
            {/each}
          </ul>
        {/if}

        {#if decisions.length > 0}
          <section class="panel decisions" aria-labelledby="decisions-heading" id="decisions">
            <h3 id="decisions-heading">Decisions ({decisions.length})</h3>
            <ul>
              {#each decisions as d (d.index)}
                <li>
                  <p class="asked"><span class="round-title">{d.title}</span>{d.rule ? ` (${d.rule})` : ''}: {d.question}</p>
                  <p>{d.answer}</p>
                </li>
              {/each}
            </ul>
          </section>
        {/if}

        {#if !approved && openQuestions.length > 0}
          <section class="panel open-questions" aria-labelledby="open-heading" id="open-questions">
            <h3 id="open-heading">Open questions ({openQuestions.length})</h3>
            <p class="hint">Answer each one before you approve; the spec lists the answers under Decisions.</p>
            <ol>
              {#each openQuestions as q (q.index)}
                <li>
                  <p><span class="round-title">{q.title}</span>{q.rule ? ` (${q.rule})` : ''}: {q.question}</p>
                  {#if q.recommendation}<p class="hint">Recommended: {q.recommendation}</p>{/if}
                  <div class="open-answer">
                    <input id="open-{q.index}" aria-label="Answer to {q.title}" placeholder="Your answer" bind:value={resolutions[q.index]} disabled={busy} />
                    <button class="button quiet" type="button" disabled={busy || !(resolutions[q.index] ?? '').trim()} onclick={() => resolve(q.index, resolutions[q.index])}>
                      Answer
                    </button>
                    {#if q.recommendation}
                      <button class="button quiet" type="button" id="accept-{q.index}" disabled={busy} onclick={() => resolve(q.index, q.recommendation)}>
                        Accept recommendation
                      </button>
                    {/if}
                  </div>
                </li>
              {/each}
            </ol>
          </section>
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
</div>
