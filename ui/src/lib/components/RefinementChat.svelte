<!--
  The refinement of a ticket (REQ-002) or of a new feature without one (REQ-037): the conversation,
  its context, and the draft. Used by /refinement/[key] and /refinement/new/[id].
-->
<script lang="ts">
  import { afterNavigate, invalidateAll } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import { CONTEXT_FILE_TYPES, MAX_CONTEXT_ITEMS, characterCount, mentions, readContextFile } from '#lib/context.ts';
  import CodeBlock from '#lib/components/CodeBlock.svelte';
  import FactoryMark from '#lib/components/FactoryMark.svelte';
  import Sentence from '#lib/components/Sentence.svelte';
  import TicketText from '#lib/components/TicketText.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import { checkResultText, refinementLabel, REFINEMENT_STEPS, stepDone, stepName } from '#lib/format.ts';
  import type { ContextItem, PlanRunsResponse, Refinement, RefinementView, ReplyResponse } from '#lib/types.ts';
  import { base } from '#lib/paths.ts';
  import { page } from '$app/state';
  import { subTaskWord, trackerName } from '#lib/tracker.ts';

  type Choice = 'yes' | 'other' | 'open';
  import { tick, untrack } from 'svelte';

  let { view }: { view: RefinementView } = $props();
  const ticket = $derived(view.ticket);
  // Jira or GitHub Issues (REQ-039 AC10): the words follow where the tickets live.
  const tracker = $derived(trackerName(page.data.me));
  const onGitHub = $derived(tracker === 'GitHub');

  /** A new feature without its issue in the tracker yet (REQ-037 AC7). */
  const newFeature = $derived(view.refinement?.newFeature ?? false);
  /** How the page names what is refined: the ticket key, or the new feature. */
  const subject = $derived(ticket.key !== '' ? ticket.key : 'this new feature');

  let refinement = $state<Refinement | null>(null);
  let answer = $state('');
  let spec = $state('');
  /** A new feature's name, editable in the draft (REQ-037 AC14). */
  let featureName = $state('');
  let subTasks = $state<string[]>([]);
  // Whether the spec and sub-tasks are open as a form; otherwise they read as text (REQ-002 AC9).
  let editingSpec = $state(false);
  /** Behaviour must not change (REQ-002 AC22). */
  let refactoring = $state(false);
  /** The hidden scenarios are running on today's code (ADR-0050). */
  let checking = $state(false);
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
  /** Sending the draft back asks for a reason first (REQ-002 AC21). */
  let sendBackDialog = $state<HTMLDialogElement>();
  let sendBackReason = $state('');
  let contextProblem = $state<string | null>(null);
  /** What is being added, shown while the orchestrator reads it and the agent asks again. */
  let adding = $state<string | null>(null);
  let fileInput = $state<HTMLInputElement>();
  /** How deep a drag with files is inside the window; above 0 the drop target shows (REQ-037 AC1). */
  let dragDepth = $state(0);

  // The page's own copy of the refinement and its fields; a new load (another ticket, a write) replaces it.
  // A live update that leaves this refinement as it was keeps what is being typed (REQ-030 AC6).
  let shown: string | undefined;
  let shownRound = '[]';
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
  /** The agent proposed the rules or examples; the developer accepts them or says what to change (REQ-002 AC23). */
  const proposing = $derived(refinement !== null && isProposal(refinement));
  /** The issues the answer names; the API adds them to the context when it is sent (REQ-037 AC12). */
  const named = $derived(refinement === null ? [] : newMentions(answer, refinement));
  const canAddContext = $derived(refinement !== null && refinement.state !== 'Approved');
  /** No free-text answer is asked for (a draft, an open round): issues are named in the context column instead. */
  const nameInContext = $derived(canAddContext && !(refinement!.state === 'Grilling' && refinement!.round.length === 0));
  /** What is typed into the context column's field (REQ-037 AC12). */
  let naming = $state('');
  const namedHere = $derived(refinement === null ? [] : newMentions(naming, refinement));
  const canSend = $derived(!busy && answer.trim() !== '');
  const grilling = $derived((refinement?.round.length ?? 0) > 0);
  /** The agent's proposed answer, offered in the side column; the answer box stays the developer's own (REQ-002 AC7). */
  const offering = $derived(refinement !== null && refinement.state === 'Grilling' && !grilling && !proposing && refinement.suggestion.trim() !== '');
  const decisions = $derived(refinement?.clarifications.filter((c) => c.answer.trim() !== '') ?? []);
  /** Every question of the round has a choice, and every "Other" has text (REQ-002 AC16). */
  const roundComplete = $derived(
    refinement !== null &&
      refinement.round.every((_, i) => choices[i] === 'yes' || choices[i] === 'open' || (choices[i] === 'other' && (others[i] ?? '').trim() !== ''))
  );
  const canSendRound = $derived(!busy && grilling && roundComplete);
  const openQuestions = $derived(refinement?.clarifications.filter((c) => c.answer.trim() === '') ?? []);
  const lastAgentText = $derived(refinement?.messages.findLast((m) => m.from === 'Agent')?.text ?? '');
  /** The rules or examples the agent proposes now, shown in the side column (REQ-002 AC23). */
  /** What the agent found in the code before its first question (REQ-002 AC25, ADR-0072). */
  const research = $derived(refinement?.codeResearch ?? { existing: [], changes: [], failed: false });
  const proposal = $derived(proposing ? parts(lastAgentText).proposal || refinement!.suggestion : '');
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

  /** The issues a text names that the API would look up: not the ticket, not in the context, while there is room. */
  function newMentions(text: string, r: Refinement): string[] {
    const room = MAX_CONTEXT_ITEMS - r.context.length;
    return room <= 0
      ? []
      : mentions(text)
          .filter((m) => m !== ticket.key && !r.context.some((c) => c.reference.toUpperCase() === m.toUpperCase()))
          .slice(0, room);
  }

  /** Adds the issues named in the context column's field (REQ-037 AC12). */
  async function addNamed(event: SubmitEvent) {
    event.preventDefault();
    if (busy || naming.trim() === '') {
      return;
    }

    busy = true;
    adding = namedHere.join(', ') || naming.trim();
    contextProblem = await attempt(() => send('POST', `/refinements/${id()}/context/named`, { text: naming }));
    if (contextProblem === null) {
      naming = '';
      await invalidateAll();
    }

    adding = null;
    busy = false;
  }

  /** Whether the agent waits for Accept or a change to its rules or examples (REQ-002 AC23). */
  function isProposal(r: Refinement): boolean {
    return r.state === 'Grilling' && (r.step === 'Rules' || r.step === 'Examples') && r.round.length === 0 && r.suggestion.trim() !== '';
  }

  async function openSpec() {
    editingSpec = true;
    await tick();
    document.getElementById('spec')?.focus();
  }

  async function closeSpec() {
    editingSpec = false;
    await tick();
    document.getElementById('edit-spec')?.focus();
  }

  function show(next: Refinement | null) {
    refinement = next;
    problem = null;
    // The agent never fills the answer box: its proposal stands in the side column (REQ-002 AC7).
    answer = '';
    spec = next?.spec ?? '';
    featureName = next?.featureName ?? '';
    subTasks = next?.subTasks.map((s) => s.summary) ?? [];
    refactoring = next?.refactoring ?? false;
    const round = JSON.stringify(next?.round ?? []);
    if (round !== shownRound) {
      shownRound = round;
      // A question with a recommendation starts with it chosen (REQ-002 AC16).
      choices = Object.fromEntries((next?.round ?? []).flatMap((q, i) => (q.recommendation ? [[i, 'yes' as Choice]] : [])));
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

  async function addFiles(event: Event) {
    const input = event.currentTarget as HTMLInputElement;
    const files = [...(input.files ?? [])];
    input.value = '';
    await addFileList(files);
  }

  async function addFileList(files: File[]) {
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

  // Files dropped anywhere on the page become context (REQ-037 AC1); the browser never opens them.
  const carriesFiles = (event: DragEvent) => event.dataTransfer?.types.includes('Files') ?? false;
  function dragEnter(event: DragEvent) {
    if (canAddContext && carriesFiles(event)) {
      dragDepth++;
    }
  }

  function dragLeave(event: DragEvent) {
    if (carriesFiles(event)) {
      dragDepth = Math.max(0, dragDepth - 1);
    }
  }

  function dragOver(event: DragEvent) {
    if (carriesFiles(event)) {
      event.preventDefault();
      if (event.dataTransfer) {
        event.dataTransfer.dropEffect = canAddContext && !busy ? 'copy' : 'none';
      }
    }
  }

  function drop(event: DragEvent) {
    if (!carriesFiles(event)) {
      return;
    }

    event.preventDefault();
    dragDepth = 0;
    if (!canAddContext) {
      return;
    }

    if (busy) {
      contextProblem = 'Not added: wait until the agent has answered, then drop the files again.';
      return;
    }

    addFileList([...(event.dataTransfer?.files ?? [])]);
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

  // A triage is a report run with one button (REQ-003 AC10, REQ-028): it reads the ticket and the code, changes nothing.
  let triaged = $state<string | null>(null);
  async function triage() {
    busy = true;
    problem = null;
    let response: PlanRunsResponse | undefined;
    const refused = await attempt(async () => (response = await send<PlanRunsResponse>('POST', '/runs/report', { runType: 'triage', ticketKey: ticket.key })));
    if (refused !== null || !response) {
      problem = refused;
    } else if (!response.accepted) {
      problem = response.problems.join(' ');
    } else {
      triaged = `Triage run ${response.runs[0].id} started. Its findings appear on the metrics page.`;
    }

    busy = false;
  }
  const askRestart = () => confirmRestart?.showModal();
  function restart() {
    confirmRestart?.close();
    return write(() => send('POST', `/refinements/${id()}/restart`));
  }

  function askSendBack() {
    sendBackReason = '';
    sendBackDialog?.showModal();
  }

  /** Sends the draft back to the rules step; the reason goes to the agent and the audit log (REQ-002 AC21, ADR-0049). */
  function sendBack(event: SubmitEvent) {
    event.preventDefault();
    const reason = sendBackReason.trim();
    if (!reason) {
      return;
    }

    sendBackDialog?.close();
    return write(() => send('POST', `/refinements/${id()}/send-back`, { reason }));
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
      subTasks: subTasks.map((summary, i) => ({ summary, description: current.subTasks[i]?.description ?? '' })),
      refactoring,
      // Only a new feature has a name to edit; null keeps it.
      name: current.newFeature ? featureName : null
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

  /** Hides or shows an example (REQ-038 AC4); the draft is saved first, so edits to the spec stay. */
  const setHidden = (rule: number, example: number, hidden: boolean) =>
    write(async () => {
      await send('PUT', `/refinements/${id()}/draft`, draft());
      await send('PUT', `/refinements/${id()}/rules/${rule}/examples/${example}`, { hidden });
    });

  /** Runs the hidden scenarios on today's code; the draft is saved first (REQ-002 AC22, ADR-0050). */
  async function checkScenarios() {
    checking = true;
    await write(async () => {
      await send('PUT', `/refinements/${id()}/draft`, draft());
      await send('POST', `/refinements/${id()}/scenario-check`);
    });
    checking = false;
  }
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

  /** Takes the agent's rules or examples as they are (REQ-002 AC23). */
  const acceptProposal = () => sendAnswer('Looks right.');

  /** Sends the agent's proposed answer as it is (REQ-002 AC7). */
  const sendSuggestion = () => sendAnswer(refinement!.suggestion);

  /** Takes the agent's proposed answer into the empty answer box to edit it (REQ-002 AC7). */
  async function useSuggestion() {
    if (answer.trim() !== '') {
      return;
    }

    answer = refinement!.suggestion;
    await tick();
    answerBox?.focus();
  }

  /** The agent's turn: its words, and below a blank line the rules or examples it proposes. */
  function parts(text: string): { say: string; proposal: string } {
    const gap = text.indexOf('\n\n');
    return gap < 0 ? { say: text, proposal: '' } : { say: text.slice(0, gap), proposal: text.slice(gap + 2) };
  }

  // Kept before sending: the refusal is saved, and its live update may replace the answer before
  // the reply comes back (REQ-030 AC6).
  async function sendAnswer(typed: string) {

    const kept = answer;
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

    // A refused answer keeps what the answer box held; the agent never fills it (REQ-002 AC7, AC14).
    // The refusal is saved too: its live update must not replace what this shows (REQ-030 AC6).
    shown = JSON.stringify([ticket.key, response.refinement]);
    show(response.refinement);
    problem = response.problem;
    answer = kept;
  }
</script>

<svelte:head><title>{ticket.key !== '' ? `Refine ${ticket.key}` : 'New feature'} · Software Factory</title></svelte:head>

<svelte:window ondragenter={dragEnter} ondragleave={dragLeave} ondragover={dragOver} ondrop={drop} />

<!-- While the agent asks, the page fills the window: the head stays on top, the answer box at the bottom (REQ-002 AC13). -->
<div class="refine" class:chat-page={refinement?.state === 'Grilling'}>
  <div class="chat-head">
    <header class="page-head">
      <div class="page-title">
        {#if ticket.key !== ''}
          <h1>Refine <span class="mono">{ticket.key}</span></h1>
        {:else}
          <h1>New feature</h1>
        {/if}
        <span class="tally">{refinementLabel(refinement?.state ?? null)}</span>
      </div>
      {#if newFeature && (refinement?.featureName ?? '') === ''}
        <p class="lead" id="feature-name-lead">Named once the idea is agreed</p>
      {:else}
        <p class="lead" id="feature-name-lead">{newFeature ? refinement?.featureName : ticket.summary}</p>
      {/if}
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
      <TicketText text={ticket.description} markdown={onGitHub} />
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
        {#if !newFeature}
          <button class="button quiet" id="triage" disabled={busy} onclick={triage} title="A report run: the kind of work, the run type that fits and the questions to the reporter (REQ-028)">Triage</button>
        {/if}
      </div>
      {#if triaged}
        <p class="hint" id="triaged" role="status">{triaged}</p>
      {/if}
    </section>
  {:else}
    <div class="refine-body">
    <div class="refine-main">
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
              {#if agent}
                {@const turn = parts(text)}
                <!-- The open proposal stands in the side column; earlier ones stay in the thread (REQ-002 AC23). -->
                {@const current = proposing && i === refinement.messages.length - 1}
                <div class="turn">
                  <p><Sentence text={turn.say} /></p>
                  {#if turn.proposal && !current}<p class="proposal"><Sentence text={turn.proposal} /></p>{/if}
                </div>
              {:else}
                <p><Sentence {text} /></p>
              {/if}
            </li>
          {/each}
        </ol>
        {#if pending !== null}
          <div class="pending" id="pending">
            <div class="message you"><span class="sr-only">You:</span><p><Sentence text={pending} /></p></div>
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
                  <div class="options">
                    {#if q.recommendation}
                      <label class="option"><input type="radio" name="round-{i}" value="yes" bind:group={choices[i]} disabled={busy} /><Icon name="tick" />Use the recommendation</label>
                    {/if}
                    <label class="option"><input type="radio" name="round-{i}" value="other" bind:group={choices[i]} disabled={busy} /><Icon name="tick" />Something else…</label>
                    <label class="option quiet"><input type="radio" name="round-{i}" value="open" bind:group={choices[i]} disabled={busy} /><Icon name="tick" />Leave open</label>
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
            <label for="answer">{proposing ? 'What should change?' : refinement.currentRule ? `Your answer for “${refinement.currentRule}”` : 'Your answer'}</label>
          </div>
          <div class="composer-box">
            <button class="attach-icon" type="button" id="attach" aria-label="Add a file to the context" title="Add a file to the context (or drop it here)" disabled={busy} onclick={() => fileInput?.click()}
              ><Icon name="paperclip" /></button
            >
            <textarea
              id="answer"
              rows="1"
              bind:this={answerBox}
              bind:value={answer}
              onkeydown={keydown}
              placeholder={proposing ? 'For example: also lock the buttons while the display is off' : onGitHub ? 'Write your answer; name an issue to add it' : 'Write your answer; name a Jira or GitHub issue to add it'}
              aria-describedby="composer-hint"
            ></textarea>
            <button class="send" type="submit" id="send" aria-label="Send" title="Send" disabled={!canSend}><Icon name="arrow-up" /></button>
          </div>
          {#if problem}
            <p class="field-problem" role="alert">{explained ? 'Not sent: see the agent’s reply above.' : problem}</p>
          {/if}
          <p class="composer-hint" id="composer-hint">
            {#if named.length > 0}
              <span class="named" id="named">Looks up {named.join(', ')} when sent; what exists joins the context.</span>
            {/if}
            Enter to send, Shift+Enter for a new line
          </p>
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
            {#if refinement.newFeature}
              <span
                ><strong>Written to {tracker}:</strong> the new issue <a class="mono" href="{base()}/refinement/{encodeURIComponent(refinement.ticketKey)}">{refinement.ticketKey}</a>, the spec as
                a comment on it and one {subTaskWord(tracker)} per rule. The hidden scenarios stay in the orchestrator.</span
              >
            {:else}
              <span><strong>Written to {tracker}:</strong> the spec as a comment on {refinement.ticketKey} and one {subTaskWord(tracker)} per rule. The hidden scenarios stay in the orchestrator.</span>
            {/if}
          </p>
        {:else}
          <ul class="ready panel" aria-label="Definition of Ready" id="ready">
            {#each refinement.definitionOfReady as check (check.label)}
              <li class="state" class:filled={check.met} class:bad={!check.met}>{check.label}</li>
            {/each}
          </ul>

          <section class="panel scenario-check" aria-labelledby="scenario-check-heading" id="scenario-check">
            <h3 id="scenario-check-heading">Today's code</h3>
            <label class="refactoring">
              <input type="checkbox" bind:checked={refactoring} disabled={busy} onchange={save} />
              Behaviour must not change (refactoring)
            </label>
            {#if refinement.scenarioCheck}
              {@const check = refinement.scenarioCheck}
              <p class="hint">
                Checked on <span class="mono">{check.commit.slice(0, 10)}</span>{check.current ? '' : ': the hidden scenarios changed since, so it no longer counts'}.
              </p>
              <ul>
                {#each check.outcomes as outcome, i (i)}
                  <li>
                    <span class="state" class:filled={outcome.result !== 'unbound'}>{outcome.scenario}</span>
                    <span class="detail">{checkResultText(outcome, refactoring)}</span>
                  </li>
                {/each}
              </ul>
            {:else}
              <p class="hint">Runs the hidden scenarios on a clean copy of today's code. It takes as long as the tests; a draft that would change nothing cannot be approved.</p>
            {/if}
            <button class="button quiet" id="check-scenarios" type="button" disabled={busy} onclick={checkScenarios}>
              {checking ? 'Running the hidden scenarios…' : "Check against today's code"}
            </button>
          </section>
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

        {#if refinement.rules.length > 0}
          <section class="panel rules" aria-labelledby="rules-heading" id="rules">
            <h3 id="rules-heading">Rules and scenarios ({refinement.rules.length})</h3>
            <p class="hint">Visible examples go to the agent and to {tracker} as feature files. Hide one or two: the factory keeps them back to check the run.</p>
            <ol class="rule-list">
              {#each refinement.rules as rule, r (r)}
                {@const visible = refinement.visibleScenarios[r]}
                <li class="rule" id="rule-{r}">
                  <div class="rule-head">
                    <span class="rule-number">Rule {r + 1}</span>
                    <strong>{rule.name}</strong>
                    {#if rule.pattern}
                      <span class="state filled">EARS, {rule.pattern}</span>
                    {:else}
                      <span class="state bad">Not EARS</span>
                    {/if}
                  </div>
                  {#if rule.requirement}
                    <p class="ears"><Sentence text={rule.requirement} /></p>
                  {/if}
                  <ul class="examples">
                    {#each rule.examples as example, e (e)}
                      <li class:hidden-example={example.hidden}>
                        <label>
                          <input
                            type="checkbox"
                            id="hide-{r}-{e}"
                            checked={example.hidden}
                            disabled={approved || busy}
                            onchange={(event) => setHidden(r, e, event.currentTarget.checked)}
                          />
                          <span class="sr-only">Hide example {e + 1} of rule {r + 1}:</span>
                          <Sentence text={example.text} />
                          <span class="example-state">{example.hidden ? 'Hidden' : 'Visible'}</span>
                        </label>
                      </li>
                    {/each}
                  </ul>
                  {#if visible}
                    <details class="feature">
                      <summary class="mono">features/{visible.fileName}</summary>
                      <CodeBlock path={visible.fileName} text={visible.content} />
                    </details>
                  {/if}
                </li>
              {/each}
            </ol>
          </section>
        {/if}

        <div class="panel form">
          {#if refinement.newFeature}
            <label for="feature-name">Name</label>
            <input id="feature-name" bind:value={featureName} maxlength="255" autocomplete="off" disabled={approved} aria-describedby="feature-name-hint" />
            <p class="hint" id="feature-name-hint">The agent named it from the idea; it becomes the summary of the {tracker} issue.</p>
          {/if}
          <!-- The spec and sub-tasks read as text, the spec highlighted as Markdown; Edit opens both (REQ-002 AC9). -->
          <div class="spec-head">
            <span class="spec-label" id="spec-label">Spec</span>
            {#if !approved && !editingSpec}
              <button class="button quiet" id="edit-spec" disabled={busy} onclick={openSpec} aria-label="Edit spec and sub-tasks">Edit</button>
            {/if}
          </div>
          {#if editingSpec && !approved}
            <textarea id="spec" rows="16" class="mono" aria-labelledby="spec-label" bind:value={spec}></textarea>
            <fieldset>
              <legend>Sub-tasks, one per rule</legend>
              {#each subTasks as _, i (i)}
                <input id="subtask-{i}" aria-label="Sub-task {i + 1}" bind:value={subTasks[i]} />
              {/each}
            </fieldset>
            <div class="actions">
              <button class="button quiet" onclick={closeSpec}>Done</button>
            </div>
          {:else}
            <div class="spec-text" id="spec-text" aria-labelledby="spec-label"><CodeBlock path="spec.md" text={spec} /></div>
            <h3 class="spec-label" id="subtasks-heading">Sub-tasks, one per rule</h3>
            <ol class="subtask-list" id="subtasks" aria-labelledby="subtasks-heading">
              {#each subTasks as summary, i (i)}
                <li>{summary}</li>
              {/each}
            </ol>
          {/if}

          {#if problem}
            <p class="field-problem" role="alert">{problem}</p>
          {/if}

          {#if !approved}
            <div class="actions">
              <button class="button primary" id="approve" disabled={!ready || busy} onclick={approve}
                >{newFeature ? `Approve and create in ${tracker}` : `Approve and write to ${tracker}`}</button
              >
              <button class="button quiet" id="save" disabled={busy} onclick={save}>Save draft</button>
              <button class="button quiet" id="send-back" disabled={busy} onclick={askSendBack}>Send back</button>
            </div>
          {/if}
        </div>

        <details class="panel scenarios">
          <summary>Hidden scenarios ({refinement.hiddenScenarios.length}), never sent to {tracker} or an agent</summary>
          {#each refinement.hiddenScenarios as scenario (scenario.fileName)}
            <h3 class="mono">{scenario.fileName}</h3>
            <CodeBlock path={scenario.fileName} text={scenario.content} />
          {/each}
        </details>
      </section>
    {/if}
    </div>
    <aside class="context" aria-labelledby="context-heading">
      {#if proposing}
        <section class="suggestion" aria-labelledby="suggestion-heading" id="suggestion">
          <h2 id="suggestion-heading">{refinement.step === 'Rules' ? 'Proposed rules' : 'Proposed examples'}</h2>
          <p class="proposal"><Sentence text={proposal} /></p>
          <div class="suggestion-actions">
            <button class="button primary" type="button" id="accept-proposal" disabled={busy} onclick={acceptProposal}>{refinement.step === 'Rules' ? 'Accept rules' : 'Accept examples'}</button>
          </div>
          <p class="suggestion-hint">Or say in the answer box what to change, in your own words.</p>
        </section>
      {:else if offering}
        <section class="suggestion" aria-labelledby="suggestion-heading" id="suggestion">
          <h2 id="suggestion-heading">Suggested answer</h2>
          <p class="proposal"><Sentence text={refinement.suggestion} /></p>
          <div class="suggestion-actions">
            <button class="button primary" type="button" id="send-suggestion" disabled={busy} onclick={sendSuggestion}>Accept</button>
            <button
              class="button quiet"
              type="button"
              id="use-suggestion"
              disabled={busy || answer.trim() !== ''}
              title={answer.trim() !== '' ? 'Your answer box holds text; clear it first' : 'Put it into your answer box to edit it'}
              onclick={useSuggestion}>Edit in answer box</button
            >
          </div>
        </section>
      {/if}
      {#if research.failed || research.existing.length > 0 || research.changes.length > 0}
        <section class="code-research" aria-labelledby="code-research-heading" id="code-research">
          <h2 id="code-research-heading">In the code today</h2>
          {#if research.failed}
            <p class="context-hint">The agent could not read the code, so it may ask about what is already there.</p>
          {:else}
            {#if research.existing.length > 0}
              <h3>Already there</h3>
              <ul>
                {#each research.existing as line, i (i)}<li>{line}</li>{/each}
              </ul>
            {/if}
            {#if research.changes.length > 0}
              <h3>To change</h3>
              <ul>
                {#each research.changes as line, i (i)}<li>{line}</li>{/each}
              </ul>
            {/if}
            <p class="context-hint">The agent asks only about what is to change.</p>
          {/if}
        </section>
      {/if}
      <div class="section-head">
        <h2 id="context-heading">Context</h2>
        <span class="tally">{refinement.context.length === 1 ? '1 item' : `${refinement.context.length} items`}</span>
      </div>
      {#if refinement.context.length > 0}
        <ul class="panel context-list" id="context">
          {#each refinement.context as item (item.kind + item.reference)}
            <li>
              <span class="context-text">
                <span class="context-ref"><span class="context-kind">{item.kind === 'File' ? 'File' : item.kind === 'JiraIssue' ? tracker : 'GitHub'}</span> <span class="mono">{item.reference}</span></span>
                {#if item.kind !== 'File'}<span class="context-title">{item.title}</span>{/if}
                <span class="context-size">{characterCount(item.characters)}{item.truncated ? ', cut at the limit' : ''}</span>
              </span>
              {#if !approved}
                <button class="remove" type="button" disabled={busy} aria-label="Remove {item.label}" title="Remove" onclick={() => removeContext(item)}><Icon name="x" /></button>
              {/if}
            </li>
          {/each}
        </ul>
      {/if}
      {#if canAddContext}
        <p class="context-hint">Drop notes or a design (text, PDF, Word) onto the chat. {onGitHub ? 'Ticket keys and GitHub issues (owner/repo#12 or an issue link) you name in the chat are added for you.' : 'Jira and GitHub issues you name in the chat are added for you.'}</p>
        {#if nameInContext}
          <form class="context-name" onsubmit={addNamed}>
            <label class="sr-only" for="context-named">Name an issue</label>
            <input id="context-named" bind:value={naming} placeholder="Name an issue: ACME-103 or a link" autocomplete="off" disabled={busy} />
            <button class="button quiet" type="submit" id="add-named" disabled={busy || naming.trim() === ''}>Add</button>
          </form>
        {/if}
        <input class="sr-only" type="file" id="context-file" multiple accept={CONTEXT_FILE_TYPES} bind:this={fileInput} onchange={addFiles} tabindex="-1" aria-hidden="true" />
        <button class="button quiet attach" type="button" id="add-file" disabled={busy} onclick={() => fileInput?.click()}><Icon name="paperclip" /> Add file</button>
        {#if adding}
          <p class="context-hint" role="status">Adding {adding}{refinement.state === 'Grilling' ? '; the agent asks again with it' : ''}…</p>
        {/if}
        {#if contextProblem}
          <p class="field-problem" role="alert">{contextProblem}</p>
        {/if}
      {/if}
    </aside>

    {#if dragDepth > 0}
      <div class="drop-target" aria-hidden="true"><Icon name="paperclip" /> Drop to add to the context</div>
    {/if}
    </div>

    <dialog class="confirm" bind:this={confirmRestart} aria-labelledby="restart-heading">
      <h2 id="restart-heading">Start over?</h2>
      <p>The conversation and the draft of {subject} are cleared, and the agent asks again from the first step. The context stays.</p>
      <div class="actions">
        <button class="button primary" type="button" onclick={restart}>Start over</button>
        <button class="button quiet" type="button" onclick={() => confirmRestart?.close()}>Keep the conversation</button>
      </div>
    </dialog>

    <dialog class="confirm" bind:this={sendBackDialog} aria-labelledby="send-back-heading">
      <form onsubmit={sendBack}>
        <h2 id="send-back-heading">Send the draft back?</h2>
        <p>The agent asks for the rules again and gets your reason. The idea, the why and the decisions stay; the rules, examples and sub-tasks are built again.</p>
        <label for="send-back-reason">Why does the draft go back?</label>
        <textarea id="send-back-reason" rows="3" required bind:value={sendBackReason}></textarea>
        <div class="actions">
          <button class="button primary" type="submit" disabled={!sendBackReason.trim()}>Send back</button>
          <button class="button quiet" type="button" onclick={() => sendBackDialog?.close()}>Keep the draft</button>
        </div>
      </form>
    </dialog>
  {/if}
</div>
