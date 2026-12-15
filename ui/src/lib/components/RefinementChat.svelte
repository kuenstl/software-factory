<!--
  The refinement of a ticket (REQ-002) or of a new feature without one (REQ-037): the conversation,
  its context, and the draft. Used by /refinement/[key] and /refinement/new/[id].
-->
<script lang="ts">
  import { afterNavigate, goto, invalidateAll } from '$app/navigation';
  import { activityHeader, newActivityKey } from '#lib/activity.ts';
  import { attempt, send } from '#lib/api.ts';
  import { CONTEXT_FILE_TYPES, MAX_CONTEXT_ITEMS, characterCount, fileSize, mentions, readContextFile } from '#lib/context.ts';
  import AgentActivity from '#lib/components/AgentActivity.svelte';
  import Breadcrumb from '#lib/components/Breadcrumb.svelte';
  import CodeBlock from '#lib/components/CodeBlock.svelte';
  import FactoryMark from '#lib/components/FactoryMark.svelte';
  import Sentence from '#lib/components/Sentence.svelte';
  import TicketText from '#lib/components/TicketText.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import IssueKey from '#lib/components/IssueKey.svelte';
  import { elapsedText } from '#lib/plan.ts';
  import { checkResultText, checkStartedBy, checkStepText, readyCheckTarget, refinementLabel, SCENARIOS_CHECKED, researchNote, REFINEMENT_STEPS, stepDone, stepName, stepsRepairedText } from '#lib/format.ts';
  import {
    type Choice,
    type RoundPick,
    alternativeOf,
    askedQuestions,
    nextUnanswered,
    offeredChoices,
    questionState,
    roundAnswer as numberedAnswer,
    roundPicks,
    tabFor
  } from '#lib/round.ts';
  import type { ContextItem, PlanRunsResponse, Refinement, RefinementView, ReplyResponse } from '#lib/types.ts';
  import { base } from '#lib/paths.ts';
  import { page } from '$app/state';
  import { approvalProgress, subTaskWord, trackerName, withdrawnText, withdrawSpecText } from '#lib/tracker.ts';
  import { tick, untrack } from 'svelte';

  /** A file in the answer box, read by the browser, that goes with the answer (REQ-037 AC1, ADR-0074). */
  type Attachment = { name: string; size: number; content?: string; data?: string };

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
  /** The issue types a new feature can be created as, the default first (REQ-jby9 AC4); a choice only with more than one. */
  const issueTypes = $derived(view.featureIssueTypes ?? []);
  let featureIssueType = $state('');
  let subTasks = $state<string[]>([]);
  /** Behaviour must not change (REQ-002 AC22). */
  let refactoring = $state(false);
  /** This page asked for a check against today's code and waits for its answer (ADR-0050). */
  let checking = $state(false);
  /** This page cancelled the check: its refusal says nothing new (REQ-002 AC35). */
  let cancelledHere = false;
  /** The clock of the check's elapsed time, once a second while a check runs (REQ-002 AC35). */
  let now = $state(Date.now());
  /** Approve was clicked: the draft says what is written to the tracker until it is done (REQ-002 AC27). */
  let approving = $state(false);
  /** The developer's choice for each question of the open round, by its position (REQ-002 AC16). */
  let choices = $state<Record<number, Choice>>({});
  /** The text of each "Other" answer in the open round, by its position. */
  let others = $state<Record<number, string>>({});
  /** The question of the open round that is shown; the others wait behind their tabs (REQ-002 AC16). */
  let activeTab = $state(0);
  /** Files in the answer box; they join the context when the answer is sent (REQ-037 AC1). */
  let attachments = $state<Attachment[]>([]);
  /** Why a file could not go into the answer box. */
  let attachProblem = $state<string | null>(null);
  /** What the developer types for each open question in the draft, by its index (REQ-002 AC20). */
  let resolutions = $state<Record<number, string>>({});
  let problem = $state<string | null>(null);
  let busy = $state(false);
  /** The answer on its way to the agent, shown in the conversation until the reply is there (REQ-002 AC14). */
  let pending = $state<string | null>(null);
  /** The key the agent reports under while it writes its turn or starts the refinement (REQ-002 AC29). */
  let activityKey = $state('');
  let starting = $state(false);
  let answerBox = $state<HTMLTextAreaElement>();
  let confirmRestart = $state<HTMLDialogElement>();
  /** Starting over: the conversation and the draft have left the page, the agent's activity shows (REQ-002 AC32). */
  let restarting = $state(false);
  /** Where the focus goes while the agent starts over. */
  let restartProgress = $state<HTMLElement>();
  /** Why starting over was refused, under the step row. */
  let restartProblem = $state<string | null>(null);
  /** Discarding asks first, and says there why it was refused (REQ-002 AC34). */
  let confirmDiscard = $state<HTMLDialogElement>();
  let discardProblem = $state<string | null>(null);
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
    // The check's progress alone changes nothing typed (REQ-002 AC35, REQ-030 AC6).
    const json = JSON.stringify([view.ticket.key, loaded && { ...loaded, checking: null, checkFailure: null }]);
    if (json !== shown) {
      shown = json;
      untrack(() => show(loaded));
    } else if (loaded) {
      untrack(() => {
        if (refinement) {
          refinement.checking = loaded.checking ?? null;
          refinement.checkFailure = loaded.checkFailure ?? null;
        }
      });
    }
  });

  const ready = $derived(refinement?.definitionOfReady.every((c) => c.met) ?? false);
  const approved = $derived(refinement?.state === 'Approved');
  /** The agent stopped asking and the draft waits for approval: the Approve step is current (REQ-002 AC31). */
  const awaitingApproval = $derived(refinement !== null && refinement.state !== 'Grilling' && !approved);
  /** The agent proposed the rules or examples; the developer accepts them or says what to change (REQ-002 AC23). */
  const proposing = $derived(refinement !== null && isProposal(refinement));
  /** The issues the answer names; the API adds them to the context when it is sent (REQ-037 AC12). */
  const named = $derived(refinement === null ? [] : newMentions(answer, refinement));
  const canAddContext = $derived(refinement !== null && refinement.state !== 'Approved');
  const canSend = $derived(!busy && answer.trim() !== '');
  const grilling = $derived((refinement?.round.length ?? 0) > 0);
  /** The answer box is shown: files go into it instead of straight into the context (ADR-0074). */
  const answering = $derived(refinement?.state === 'Grilling' && !grilling);
  /** What the developer has agreed to so far, listed as links in the side column (REQ-002 AC7). */
  const agreed = $derived(
    refinement === null
      ? []
      : [
          { id: 'idea', label: 'Idea', text: stepDone(refinement.step, 'Idea') ? refinement.idea : '' },
          { id: 'why', label: 'Why', text: stepDone(refinement.step, 'Why') ? refinement.why : '' }
        ].filter((a) => a.text.trim() !== '')
  );
  const agreedRules = $derived(refinement !== null && refinement.state === 'Grilling' && stepDone(refinement.step, 'Rules') ? refinement.rules : []);
  /** The agent's proposed answer, offered in its turn; the answer box stays the developer's own (REQ-002 AC7). */
  const offering = $derived(refinement !== null && refinement.state === 'Grilling' && !grilling && !proposing && refinement.suggestion.trim() !== '');
  const decisions = $derived(refinement?.clarifications.filter((c) => c.answer.trim() !== '') ?? []);
  /** Every question of the round has a choice, and every "Other" has text (REQ-002 AC16). */
  const roundComplete = $derived(
    refinement !== null &&
      refinement.round.every((_, i) => questionState(choices[i], others[i]) !== 'none')
  );
  const canSendRound = $derived(!busy && grilling && roundComplete);
  const openQuestions = $derived(refinement?.clarifications.filter((c) => c.answer.trim() === '') ?? []);
  const lastAgentText = $derived(refinement?.messages.findLast((m) => m.from === 'Agent')?.text ?? '');
  /** What the agent found in the code before its first question, and again for the rules (REQ-002 AC25, ADR-0073). */
  const research = $derived(refinement?.codeResearch ?? { existing: [], changes: [], failed: false, readAt: null });
  /** The rules or examples the agent proposes now, shown in its turn with Accept (REQ-002 AC23). */
  const proposal = $derived(proposing ? parts(lastAgentText).proposal || refinement!.suggestion : '');
  // A refusal the agent explained in its last turn is not said twice (REQ-002 AC14).
  const explained = $derived(problem !== null && lastAgentText.includes(problem));

  /**
   * Brings the newest turn into view (REQ-002 AC13). While the agent asks, the chat column scrolls to
   * its very bottom, so the newest turn, its buttons, the round and the answer box all show; once it
   * stops, the conversation is folded and the page starts at its top, where the draft is (AC30, ADR-0083).
   */
  function showNewest(smooth: boolean) {
    const behavior = smooth && !window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'smooth' : 'auto';
    const column = chatColumn();
    if (column) {
      // Pinned, the column follows its end while the content still grows: the composer that replaces a
      // round, or a proposal laid out after this scroll (REQ-002 AC13). One scroll to the height of the
      // moment fell short in WebKitGTK, the desktop app's engine on Ubuntu.
      pinned = true;
      column.scrollTo({ top: column.scrollHeight, behavior });
      return;
    }

    // In the desktop window the column scrolls, not the window (REQ-017 AC10).
    document.querySelector('.shell.framed .main')?.scrollTo({ top: 0, behavior });
    window.scrollTo({ top: 0, behavior });
  }

  /** The column that scrolls while the agent asks; `null` on the draft, where the page scrolls. */
  const chatColumn = () => document.querySelector('.chat-page')?.closest<HTMLElement>('.main') ?? null;

  /** The column keeps to its end: set by reaching the end or by `showNewest`, cleared by scrolling up. */
  let pinned = true;

  // Opening the page shows the newest turn: after the router has set the scroll position.
  afterNavigate(() => tick().then(() => showNewest(false)));

  // A turn added, a round or a proposal shown while the page is open comes into view.
  let shownTurns = '';
  $effect(() => {
    const now = [refinement?.messages.length ?? 0, pending ?? '', refinement?.round.length ?? 0, refinement?.suggestion ?? '', refinement?.state ?? ''].join('|');
    const changed = shownTurns !== '' && now !== shownTurns;
    shownTurns = now;
    if (changed) {
      tick().then(() => showNewest(false));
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

  /** Whether the agent waits for Accept or a change to its rules or examples (REQ-002 AC23). */
  function isProposal(r: Refinement): boolean {
    return r.state === 'Grilling' && (r.step === 'Rules' || r.step === 'Examples') && r.round.length === 0 && r.suggestion.trim() !== '';
  }

  function show(next: Refinement | null) {
    refinement = next;
    problem = null;
    // The agent never fills the answer box: its proposal stands in the side column (REQ-002 AC7).
    answer = '';
    spec = next?.spec ?? '';
    featureName = next?.featureName ?? '';
    featureIssueType = next?.featureIssueType || (view.featureIssueTypes?.[0] ?? '');
    subTasks = next?.subTasks.map((s) => s.summary) ?? [];
    refactoring = next?.refactoring ?? false;
    const round = JSON.stringify(next?.round ?? []);
    if (round !== shownRound) {
      shownRound = round;
      // Nothing starts chosen: the recommendation is highlighted, the developer picks it (REQ-002 AC16, ADR-t6ss).
      choices = {};
      others = {};
      activeTab = 0;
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
    await (answering ? attach(files) : addFileList(files));
  }

  /** Puts files into the answer box; the browser reads them now and says at once what it cannot take (ADR-0074). */
  async function attach(files: File[]) {
    attachProblem = null;
    for (const file of files) {
      const room = MAX_CONTEXT_ITEMS - refinement!.context.length - attachments.filter((a) => a.name !== file.name).length;
      if (room <= 0) {
        attachProblem = `${file.name} was not attached: the context holds at most ${MAX_CONTEXT_ITEMS} items.`;
        return;
      }

      const read = await readContextFile(file);
      if ('problem' in read) {
        attachProblem = read.problem;
        return;
      }

      // The same name again replaces the file in the box.
      attachments = [...attachments.filter((a) => a.name !== read.name), { ...read, size: file.size }];
    }

    answerBox?.focus();
  }

  function detach(name: string) {
    attachments = attachments.filter((a) => a.name !== name);
    attachProblem = null;
    answerBox?.focus();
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

    const files = [...(event.dataTransfer?.files ?? [])];
    // With the answer box shown, a dropped file goes into it; elsewhere it is added at once (ADR-0074).
    if (answering) {
      attach(files);
    } else {
      addFileList(files);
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

  /** Starts the refinement; the agent reads the code first, and the page says what it is doing (REQ-002 AC25, AC29). */
  async function start() {
    activityKey = newActivityKey();
    starting = true;
    await write(() => send('POST', `/refinements/${encodeURIComponent(ticket.key)}/start`, undefined, fetch, activityHeader(activityKey)));
    starting = false;
  }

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

  /**
   * Starts over (REQ-002 AC32, ADR-gzq6): the conversation and the draft leave the page at once, and the
   * agent's activity shows in their place until its first question is there. A refusal brings them back.
   */
  async function restart() {
    confirmRestart?.close();
    busy = true;
    problem = null;
    restartProblem = null;
    activityKey = newActivityKey();
    restarting = true;
    await tick();
    restartProgress?.focus();
    const refused = await attempt(() => send('POST', `/refinements/${id()}/restart`, undefined, fetch, activityHeader(activityKey)));
    if (refused === null) {
      await invalidateAll();
    }

    restarting = false;
    busy = false;
    restartProblem = refused;
  }

  function askDiscard() {
    discardProblem = null;
    confirmDiscard?.showModal();
  }

  /** Deletes the refinement and goes to the Refine list (REQ-002 AC34); a refusal stays in the dialog. */
  async function discard() {
    busy = true;
    discardProblem = null;
    const refused = await attempt(() => send('DELETE', `/refinements/${id()}`));
    busy = false;
    if (refused !== null) {
      discardProblem = refused;
      return;
    }

    confirmDiscard?.close();
    await goto(`${base()}/refinement`, { invalidateAll: true });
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
      name: current.newFeature ? featureName : null,
      // Only a new feature with a choice of types sends one; null keeps it.
      issueType: current.newFeature && issueTypes.length > 1 ? featureIssueType : null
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

  /**
   * Runs the hidden scenarios on today's code; the draft is saved first (REQ-002 AC22, ADR-0050). The check runs in the
   * background: the page stays usable and shows its progress from live updates (AC35, ADR-mj3n).
   * `rewrite` asks the step writer again first (REQ-qj87 AC1, ADR-phw6).
   */
  async function checkScenarios(rewrite = false) {
    checking = true;
    cancelledHere = false;
    await write(() => send('PUT', `/refinements/${id()}/draft`, draft()));
    if (problem !== null) {
      checking = false;
      return;
    }

    const refused = await attempt(() => send('POST', `/refinements/${id()}/${rewrite ? 'steps/rewrite' : 'scenario-check'}`));
    checking = false;
    if (refused === null || cancelledHere) {
      await invalidateAll();
    }

    problem = cancelledHere ? null : refused;
  }

  const writeStepsAgain = () => checkScenarios(true);

  /** Stops the check in progress; it stores nothing (REQ-002 AC35). */
  async function cancelCheck() {
    cancelledHere = true;
    const refused = await attempt(() => send('POST', `/refinements/${id()}/scenario-check/cancel`));
    if (refused !== null) {
      cancelledHere = false;
      problem = refused;
    }

    await invalidateAll();
  }
  /** Approves; each sub-task created reaches the page through live updates, so the progress follows (REQ-002 AC27). */
  async function approve() {
    approving = true;
    await write(async () => {
      await send('PUT', `/refinements/${id()}/draft`, draft());
      await send('POST', `/refinements/${id()}/approve`);
    });
    approving = false;
  }

  /** Makes the approved spec a draft again, to send it back to the chat (REQ-002 AC36, ADR-r836). */
  let withdrawing = $state(false);
  async function unapprove() {
    withdrawing = true;
    await write(() => send('POST', `/refinements/${id()}/unapprove`));
    withdrawing = false;
  }

  /** The issue exists once an approval created it, also after the approval was withdrawn (ADR-r836). */
  const issueExists = $derived(approved || (newFeature && (refinement?.ticketKey ?? '') !== ''));

  const approval = $derived(approving && refinement !== null ? approvalProgress(refinement, tracker) : null);

  /** The round's choices as the numbered lines the API reads; questions left open are left out (REQ-002 AC17). */
  const roundAnswer = () => numberedAnswer(refinement!.round, choices, others);

  /** Shows a question of the round and moves the focus to its tab (ARIA tabs pattern). */
  async function showQuestion(i: number, focus = true) {
    activeTab = i;
    if (focus) {
      await tick();
      document.getElementById(`round-tab-${i}`)?.focus();
    }
  }

  function tabKeydown(event: KeyboardEvent) {
    const next = tabFor(event.key, activeTab, refinement!.round.length);
    if (next !== null) {
      event.preventDefault();
      showQuestion(next);
    }
  }

  /** A choice was made: Something else opens its field, the others move on to the next question without one. */
  async function chose(i: number, choice: Choice) {
    choices[i] = choice;
    await tick();
    if (choice === 'other') {
      document.getElementById(`other-${i}`)?.focus();
      return;
    }

    const next = nextUnanswered(choices, refinement!.round.length, i);
    if (next !== i) {
      showQuestion(next, false);
    } else if (canSendRound) {
      // The last question got its answer: Send answers is next.
      document.getElementById('send-round')?.focus();
    }
  }

  /** The keys 1 to 5 pick an answer of the shown question, as in a terminal (REQ-002 AC16, ADR-k2d5). */
  function optionKeydown(event: KeyboardEvent, i: number, offered: Choice[]) {
    const target = event.target as HTMLElement;
    if (busy || target.matches('input:not([type=radio]), textarea') || event.ctrlKey || event.metaKey || event.altKey) {
      return;
    }

    const picked = offered[Number(event.key) - 1];
    if (picked) {
      event.preventDefault();
      chose(i, picked);
    }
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

  /** What Accept sends for the agent's rules or examples; the thread shows a thumbs-up instead (ADR-0077). */
  const ACCEPTED = 'Looks right.';

  /** Takes the agent's rules or examples as they are (REQ-002 AC23). */
  const acceptProposal = () => sendAnswer(ACCEPTED);

  /** The turn at `i` only accepts the proposal of the turn before it: it shows as a thumbs-up there, not as a turn of its own. */
  function acceptsProposal(i: number): boolean {
    const message = refinement!.messages[i];
    const before = refinement!.messages[i - 1];
    return message.from !== 'Agent' && message.text.trim() === ACCEPTED && before?.from === 'Agent' && parts(before.text).proposal !== '';
  }

  /** The proposal in the agent's turn at `i` was accepted, or is being accepted right now. */
  function proposalAccepted(i: number): boolean {
    const last = refinement!.messages.length - 1;
    return i < last ? acceptsProposal(i + 1) : pending === ACCEPTED;
  }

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

  /** A sent round answer read against the round before it, so the thread names each question (ADR-0077). */
  function picksFor(text: string, before: string | undefined): RoundPick[] | null {
    const asked = before === undefined ? null : askedQuestions(before);
    return asked === null ? null : roundPicks(text, asked);
  }

  /** The lines of a proposal, each a row of its card; a rule ("Name: EARS sentence") gives its name apart. */
  function proposalLines(text: string): { name: string; text: string }[] {
    return text
      .split('\n')
      .map((line) => line.trim())
      .filter((line) => line !== '')
      .map((line) => {
        const rule = /^([^:]{1,80}): (.+)$/.exec(line);
        return rule && !/^given\b/i.test(line) ? { name: rule[1], text: rule[2] } : { name: '', text: line };
      });
  }

  /** The turns the folded conversation holds: an accepted proposal's thumbs-up is no turn of its own (REQ-002 AC30). */
  function turnCount(r: Refinement): string {
    const turns = r.messages.filter((_, i) => !acceptsProposal(i)).length;
    return turns === 1 ? '1 turn' : `${turns} turns`;
  }

  /** The first ready check not met; the approval bar names it and leads to where it is put right (REQ-002 AC30). */
  const missing = $derived(refinement?.definitionOfReady.find((c) => !c.met) ?? null);
  /** Approval needs a check against today's code that is not there yet: the approval bar runs it (REQ-002 AC22, ADR-k99k). */
  const checkDue = $derived(refinement?.definitionOfReady.some((c) => !c.met && c.label === SCENARIOS_CHECKED) ?? false);
  /** The section of the draft that puts the missing check right; the approval bar links there, unless its own button does it. */
  const missingTarget = $derived(missing === null || missing.label === SCENARIOS_CHECKED ? null : readyCheckTarget(missing.label));
  // REQ-038 AC10: with hidden scenarios off there is nothing to hide and nothing to check against today's code.
  const hiddenOn = $derived(refinement?.hiddenScenariosOn ?? true);
  /** A checked hidden scenario has a step without a binding: the draft says what to do about it (ADR-0081). */
  const unbound = $derived(refinement?.scenarioCheck?.outcomes.filter((o) => o.result === 'unbound') ?? []);

  /** The check against today's code in progress, from this page or another, or the factory's own (REQ-002 AC35). */
  const run = $derived(refinement?.checking ?? null);
  const checkRunning = $derived(checking || run !== null);
  const checkElapsed = $derived(run ? elapsedText(now - Date.parse(run.startedAt)) : '');
  /** After a check, or one that failed, the button checks again (REQ-002 AC35). */
  const checkLabel = $derived(refinement?.scenarioCheck || refinement?.checkFailure ? 'Check again' : "Check against today's code");

  // The check's elapsed time, once a second while it runs.
  $effect(() => {
    if (run === null) {
      return;
    }

    now = Date.now();
    const timer = setInterval(() => (now = Date.now()), 1000);
    return () => clearInterval(timer);
  });

  /** What the approval bar says about the Definition of Ready (REQ-002 AC30); while a check runs, that it runs (AC35). */
  const readiness = $derived.by(() => {
    const checks = refinement?.definitionOfReady ?? [];
    const met = checks.filter((c) => c.met).length;
    // Approve waits for the check, so the line says it runs even when the draft was ready before it.
    if (checkRunning) {
      return `${met} of ${checks.length} checks met. Checking against today's code…`;
    }

    return missing ? `${met} of ${checks.length} checks met. Not yet: ${missing.label}` : `Ready to approve: ${met} of ${checks.length} checks met`;
  });

  /** What approval writes, as the approval bar says it (REQ-002 AC30). */
  const approvalWrites = $derived(
    // A withdrawn approval left a new feature its issue (ADR-r836): approving again writes only the comment.
    `${newFeature && !refinement?.ticketKey ? `Creates the issue and the spec comment in ${tracker}` : `Writes the spec as a comment in ${tracker}`}; ${subTaskWord(tracker)}s follow when the plan is approved`
  );

  /** The chat column is scrolled up from its end: a button offers to go back down (REQ-002 AC13, ADR-0077). */
  let awayFromEnd = $state(false);
  $effect(() => {
    if (refinement?.state !== 'Grilling') {
      awayFromEnd = false;
      return;
    }

    const column = chatColumn();
    const content = column?.querySelector('.chat-page');
    if (!column || !content) {
      return;
    }

    const gap = () => column.scrollHeight - column.clientHeight - column.scrollTop;
    // A smooth scroll to the end (the button) passes through gaps on its way: only a scroll up unpins.
    let last = column.scrollTop;
    const scrolled = () => {
      if (column.scrollTop < last - 1 && gap() > 48) {
        pinned = false;
      } else if (gap() <= 48) {
        pinned = true;
      }

      last = column.scrollTop;
      awayFromEnd = !pinned && gap() > 48;
    };
    // The window or the content changed size: a pinned column goes on showing the end.
    const resized = () => {
      if (pinned && gap() > 0) {
        column.scrollTop = column.scrollHeight;
      }

      last = column.scrollTop;
      awayFromEnd = !pinned && gap() > 48;
    };
    resized();
    column.addEventListener('scroll', scrolled, { passive: true });
    const observer = new ResizeObserver(resized);
    observer.observe(column);
    observer.observe(content);
    return () => {
      column.removeEventListener('scroll', scrolled);
      observer.disconnect();
    };
  });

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
    activityKey = newActivityKey();
    const files = attachments.map((a) => (a.data !== undefined ? { name: a.name, data: a.data } : { name: a.name, content: a.content }));
    let response: ReplyResponse | undefined;
    const refused = await attempt(async () => (response = await send<ReplyResponse>('POST', `/refinements/${id()}/reply`, { answer: typed, files }, fetch, activityHeader(activityKey))));
    if (refused !== null || !response) {
      pending = null;
      busy = false;
      problem = refused;
      return;
    }

    if (response.accepted) {
      // The files went with the answer; the context column lists them now.
      attachments = [];
      attachProblem = null;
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

{#snippet proposalCard(text: string)}
  <!-- One row per line, a hairline between them; a rule's name before its EARS sentence in 600 (ADR-0077). -->
  <ul class="proposal">
    {#each proposalLines(text) as line, n (n)}
      <li>
        {#if line.name}<strong class="proposal-name">{line.name}</strong>{/if}
        <Sentence text={line.text} />
      </li>
    {/each}
  </ul>
{/snippet}

{#snippet roundPicksList(picks: RoundPick[])}
  <!-- A sent round: each question's title and the decision itself, so a later proposal can be checked against it; never "1. yes" (ADR-0077). -->
  <ul class="round-picks">
    {#each picks as pick, n (n)}
      <li class={pick.picked}>
        <span class="round-pick-head"
          ><span class="round-title">{pick.title}</span>{#if pick.picked === 'recommendation'}<span class="pick-tag">Recommended</span>{:else if pick.picked === 'alternative'}<span
              class="pick-tag">Alternative</span
            >{:else if pick.picked === 'own'}<span
              class="pick-tag">Your answer</span
            >{/if}</span
        >
        {#if pick.picked === 'open'}
          <span class="pick">Left open</span>
        {:else}
          <span class="pick"><Sentence text={pick.text} /></span>
        {/if}
      </li>
    {/each}
  </ul>
{/snippet}

{#snippet conversation(refinement: Refinement)}
      <div class="thread" role="log" aria-label="Conversation">
        <ol class="messages" id="messages">
          {#each refinement.messages as message, i (i)}
            {#if !acceptsProposal(i)}
            {@const agent = message.from === 'Agent'}
            <!-- A round's questions stand in the tabs while it is open, and in the answer below it once sent: here only its first line (ADR-0077). -->
            {@const text = agent && askedQuestions(message.text) !== null ? message.text.split('\n')[0] : message.text}
            {@const picks = agent ? null : picksFor(message.text, refinement.messages[i - 1]?.text)}
            <li class="message {agent ? 'agent' : 'you'}">
              {#if agent}<span class="avatar" aria-hidden="true"><FactoryMark /></span>{/if}
              <span class="sr-only">{agent ? 'Agent' : 'You'}:</span>
              {#if agent}
                {@const turn = parts(text)}
                <!-- The open proposal stands in the newest turn with its buttons; earlier ones stay as they were (REQ-002 AC7, AC23, ADR-0074). -->
                {@const newest = i === refinement.messages.length - 1 && pending === null}
                <div class="turn">
                  <p><Sentence text={turn.say} /></p>
                  {#if newest && refinement.state !== 'Grilling'}
                    <!-- The agent's last word points at the outcome below the opened conversation (REQ-002 AC31). -->
                    <a class="go-to-draft" id="go-to-draft" href="#draft">{approved ? 'Go to the approved spec' : 'Go to draft'}<Icon name="arrow-down" /></a>
                  {/if}
                  {#if newest && proposing}
                    <section class="suggestion" aria-labelledby="suggestion-heading" id="suggestion">
                      <h3 id="suggestion-heading">{refinement.step === 'Rules' ? 'Proposed rules' : 'Proposed examples'}</h3>
                      {@render proposalCard(proposal)}
                      <div class="suggestion-actions">
                        <button class="button primary" type="button" id="accept-proposal" disabled={busy} onclick={acceptProposal}>{refinement.step === 'Rules' ? 'Accept rules' : 'Accept examples'}</button>
                        <span class="suggestion-hint">or say below what to change, in your own words</span>
                      </div>
                    </section>
                  {:else if newest && offering}
                    <section class="suggestion" aria-labelledby="suggestion-heading" id="suggestion">
                      <h3 id="suggestion-heading">Suggested answer</h3>
                      {@render proposalCard(refinement.suggestion)}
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
                  {:else if turn.proposal}
                    <div class="proposal-block">
                      {@render proposalCard(turn.proposal)}
                      {#if proposalAccepted(i)}
                        <!-- Accepted as it was: a thumbs-up on the proposal instead of a "Looks right." turn (ADR-0077). -->
                        <span class="accepted-mark" title="You accepted this"><Icon name="thumbs-up" /><span class="sr-only">You accepted this.</span></span>
                      {/if}
                    </div>
                  {/if}
                </div>
              {:else if picks}
                {@render roundPicksList(picks)}
              {:else}
                <p><Sentence {text} /></p>
              {/if}
            </li>
            {/if}
          {/each}
        </ol>
        {#if pending !== null}
          {@const pendingPicks = picksFor(pending, refinement.messages.at(-1)?.text)}
          <div class="pending" id="pending">
            {#if pending !== ACCEPTED || !proposalAccepted(refinement.messages.length - 1)}
              <div class="message you">
                <span class="sr-only">You:</span>
                {#if pendingPicks}{@render roundPicksList(pendingPicks)}{:else}<p><Sentence text={pending} /></p>{/if}
              </div>
            {/if}
            <AgentActivity key={activityKey} />
          </div>
        {/if}
      </div>
{/snippet}

<svelte:head><title>{ticket.key !== '' ? `Refine ${ticket.key}` : 'New feature'} · Software Factory</title></svelte:head>

<svelte:window ondragenter={dragEnter} ondragleave={dragLeave} ondragover={dragOver} ondrop={drop} />

<!-- While the agent asks, the page fills the window: the head stays on top, the answer box at the bottom (REQ-002 AC13). -->
<div class="refine" class:chat-page={refinement?.state === 'Grilling'}>
  <div class="chat-head">
    <header class="page-head">
      <Breadcrumb section="refinement" current={ticket.key !== '' ? ticket.key : 'New feature'} />
      <div class="page-title">
        {#if ticket.key !== ''}
          <h1>Refine <IssueKey key={ticket.key} url={ticket.url} {tracker} /></h1>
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
          <!-- The outcome is a step of its own: current while a draft waits, done once approved (REQ-002 AC31). -->
          <li class="state" id="approve-step" class:filled={approved} class:current={awaitingApproval} aria-current={awaitingApproval ? 'step' : undefined}>Approve</li>
        </ol>
        {#if !approved}
          <div class="chat-bar-actions">
            <button class="button quiet" type="button" id="start-over" disabled={busy} onclick={askRestart}>{restarting ? 'Starting over…' : 'Start over'}</button>
            <!-- A withdrawn approval wrote to the tracker: the refinement can be sent back or started over, not discarded (ADR-r836). -->
            {#if !refinement.withdrawnAt}
              <button class="button quiet" type="button" id="discard" disabled={busy} onclick={askDiscard}>Discard</button>
            {/if}
          </div>
        {/if}
      </div>
      {#if restartProblem}
        <p class="field-problem" id="restart-problem" role="alert">{restartProblem}</p>
      {/if}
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
      {#if starting}
        <AgentActivity key={activityKey} />
      {/if}
      {#if triaged}
        <p class="hint" id="triaged" role="status">{triaged}</p>
      {/if}
    </section>
  {:else if restarting}
    <!-- Starting over: the old conversation and draft are gone at once; the agent's work shows until its first question (REQ-002 AC32). -->
    <section class="chat restarting" id="restarting" aria-labelledby="restarting-heading" tabindex="-1" bind:this={restartProgress}>
      <h2 id="restarting-heading" class="restarting-heading">Starting over</h2>
      <p class="restarting-note">The conversation and the draft are cleared; the context stays. The agent asks again from the first step.</p>
      <div class="thread">
        <AgentActivity key={activityKey} />
      </div>
    </section>
  {:else}
    <div class="refine-body">
    <div class="refine-main">
    <section class="chat" aria-labelledby="conversation-heading">
      <h2 id="conversation-heading" class="sr-only">Conversation</h2>
      <!-- Once the agent stops asking, the conversation folds and the draft comes first (REQ-002 AC30, ADR-0083). -->
      {#if refinement.state === 'Grilling'}
        {@render conversation(refinement)}
      {:else}
        <details class="panel conversation-fold" id="conversation">
          <summary>Conversation <span class="tally">{turnCount(refinement)}</span></summary>
          {@render conversation(refinement)}
        </details>
      {/if}

      {#if grilling}
        <!-- A round is a row of tabs, one question at a time, as in the Copilot CLI (REQ-002 AC16, ADR-0074); the titles carry no state mark, only the accessible name does (ADR-t6ss). -->
        <form class="composer round" onsubmit={answerRound} aria-labelledby="round-heading">
          <h3 id="round-heading" class="round-heading">Your answers</h3>
          <div class="round-tabs" role="tablist" aria-labelledby="round-heading" tabindex="-1" onkeydown={tabKeydown}>
            {#each refinement.round as q, i (i)}
              {@const state = questionState(choices[i], others[i])}
              <button
                type="button"
                role="tab"
                class="round-tab {state}"
                id="round-tab-{i}"
                aria-selected={i === activeTab}
                aria-controls="round-panel-{i}"
                tabindex={i === activeTab ? 0 : -1}
                onclick={() => showQuestion(i)}
              >
                <span class="round-tab-title">{q.title}</span>
                <span class="sr-only">{state === 'answered' ? ', answered' : state === 'open' ? ', left open' : ', no answer yet'}</span>
              </button>
            {/each}
          </div>
          <div class="round-panels" id="round">
            {#each refinement.round as q, i (i)}
              {@const offered = offeredChoices(q.recommendation !== '', q.alternatives.length)}
              <div class="round-panel" role="tabpanel" tabindex="-1" id="round-panel-{i}" aria-labelledby="round-tab-{i}" hidden={i !== activeTab} onkeydown={(event) => optionKeydown(event, i, offered)}>
                <fieldset>
                  <!-- The tab names the question and the step counts it; the legend keeps both for screen readers. -->
                  <legend><span class="sr-only">{i + 1} of {refinement.round.length}, {q.title}: </span>{q.question}</legend>
                  <div class="options">
                    {#each offered as option, n (option)}
                      {@const alternative = alternativeOf(option)}
                      <!-- The recommendation is the first option itself, not a line above it; an alternative names its consequence below it (ADR-k2d5). -->
                      <label class="option" class:quiet={option === 'open'} class:recommended={option === 'yes'}
                        ><input
                          type="radio"
                          name="round-{i}"
                          value={option}
                          checked={choices[i] === option}
                          disabled={busy}
                          aria-describedby={alternative === null ? undefined : `consequence-${i}-${alternative}`}
                          onchange={() => chose(i, option)}
                        /><span class="option-key" aria-hidden="true">{n + 1}</span
                        >{#if option === 'yes'}<span class="option-text"><span class="option-tag">Recommended</span> {q.recommendation}</span>{:else if alternative !== null}<span
                            class="option-text"
                            >{q.alternatives[alternative].answer}{#if q.alternatives[alternative].consequence}<span class="option-consequence" id="consequence-{i}-{alternative}"
                                >{q.alternatives[alternative].consequence}</span
                              >{/if}</span
                          >{:else}<span class="option-text">{option === 'other' ? 'Something else…' : 'Leave open'}</span>{/if}<Icon name="tick" /></label
                      >
                    {/each}
                  </div>
                  {#if choices[i] === 'other'}
                    <input class="other-answer" id="other-{i}" aria-label="Your answer to {q.title}" placeholder="Your answer" bind:value={others[i]} disabled={busy} />
                  {/if}
                </fieldset>
              </div>
            {/each}
          </div>
          {#if problem}
            <p class="field-problem" role="alert">{explained ? 'Not sent: see the agent’s reply above.' : problem}</p>
          {/if}
          <div class="round-actions">
            <button class="button primary" type="submit" id="send-round" disabled={!canSendRound}>Send answers</button>
            <button class="button quiet" type="button" id="move-on" disabled={busy} onclick={moveOn} aria-describedby="move-on-hint">Move on</button>
            <p class="hint" id="move-on-hint">Move on leaves them open for the draft. Keys 1–{offeredChoices(refinement.round[activeTab]?.recommendation !== '', refinement.round[activeTab]?.alternatives.length ?? 0).length} pick.</p>
          </div>
        </form>
      {:else if refinement.state === 'Grilling'}
        <form class="composer" onsubmit={reply}>
          <!-- The label is for screen readers only; the placeholder and the turn above say what to write (ADR-0077). -->
          <div class="composer-head sr-only">
            <label for="answer">{proposing ? 'What should change?' : refinement.currentRule ? `Your answer for “${refinement.currentRule}”` : 'Your answer'}</label>
          </div>
          {#if awayFromEnd}
            <button class="to-end" type="button" id="to-end" aria-label="Scroll to the end" title="Scroll to the end" onclick={() => showNewest(true)}><Icon name="arrow-down" /></button>
          {/if}
          <div class="composer-box">
            {#if attachments.length > 0}
              <ul class="attachments" id="attachments" aria-label="Attached files">
                {#each attachments as file (file.name)}
                  <li class="attachment">
                    <Icon name="paperclip" />
                    <span class="attachment-name mono">{file.name}</span>
                    <span class="attachment-size">{fileSize(file.size)}</span>
                    <button class="remove" type="button" disabled={busy} aria-label="Take {file.name} out" title="Take out" onclick={() => detach(file.name)}><Icon name="x" /></button>
                  </li>
                {/each}
              </ul>
            {/if}
            <button class="attach-icon" type="button" id="attach" aria-label="Attach a file" title="Attach a file; it goes to the context with your answer (or drop it here)" disabled={busy} onclick={() => fileInput?.click()}
              ><Icon name="paperclip" /></button
            >
            <input class="sr-only" type="file" id="context-file" multiple accept={CONTEXT_FILE_TYPES} bind:this={fileInput} onchange={addFiles} tabindex="-1" aria-hidden="true" />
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
          {#if attachProblem}
            <p class="field-problem" role="alert">{attachProblem}</p>
          {/if}
          {#if problem}
            <p class="field-problem" role="alert">{explained ? 'Not sent: see the agent’s reply above.' : problem}</p>
          {/if}
          <p class="composer-hint" id="composer-hint">
            {#if attachments.length > 0}
              <span class="named" id="attached">{attachments.length === 1 ? 'The file joins' : 'The files join'} the context when sent.</span>
            {/if}
            {#if named.length > 0}
              <span class="named" id="named">Looks up {named.join(', ')} when sent; what exists joins the context.</span>
            {/if}
            Enter to send, Shift+Enter for a new line
          </p>
        </form>
      {/if}
    </section>

    {#if refinement.state !== 'Grilling'}
      <section class="draft" id="draft" aria-labelledby="draft-heading">
        <div class="section-head">
          <h2 id="draft-heading">{approved ? 'Approved spec' : 'Draft'}</h2>
          {#if approved}
            <span class="state filled">Approved by {refinement.approvedBy}</span>
          {/if}
        </div>

        {#if approved}
          <div class="notice approved-notice" id="approved-notice">
            <Icon name="check" />
            {#if refinement.newFeature}
              <span
                ><strong>Written to {tracker}:</strong> the new issue <IssueKey key={refinement.ticketKey} url={ticket.url} {tracker} />, and the spec as a comment on it.
                {subTaskWord(tracker)[0].toUpperCase() + subTaskWord(tracker).slice(1)}s follow when the plan is approved. The hidden scenarios stay in the orchestrator.</span
              >
            {:else}
              <span
                ><strong>Written to {tracker}:</strong> the spec as a comment on <IssueKey key={refinement.ticketKey} url={ticket.url} {tracker} />.
                {subTaskWord(tracker)[0].toUpperCase() + subTaskWord(tracker).slice(1)}s follow when the plan is approved. The hidden scenarios stay in the orchestrator.</span
              >
            {/if}
            <a class="button primary next-step" id="plan-it" href="{base()}/plan/{encodeURIComponent(refinement.ticketKey)}">Plan it</a>
          </div>
        {:else}
          <ul class="ready panel" aria-label="Definition of Ready" id="ready">
            {#each refinement.definitionOfReady as check (check.label)}
              <li class="state" class:filled={check.met} class:bad={!check.met}>{check.label}</li>
            {/each}
          </ul>
        {/if}

        {#if approved}
          <!-- REQ-002 AC36 (ADR-r836): the spec becomes a draft again, to chat about it once more; refused while its plan is approved. -->
          <div class="withdraw">
            <p class="hint" id="withdraw-hint">{withdrawSpecText(refinement.ticketKey, tracker)}</p>
            <button class="button quiet" id="unapprove" type="button" disabled={busy} onclick={unapprove} aria-describedby="withdraw-hint"
              >{withdrawing ? 'Withdrawing…' : 'Withdraw approval'}</button
            >
          </div>
        {:else if refinement.withdrawnBy}
          <p class="notice" id="withdrawn-notice"><Icon name="info" /><span>{withdrawnText(refinement.withdrawnBy, refinement.ticketKey, tracker)}</span></p>
        {/if}

        {#if problem && approved}
          <p class="field-problem" role="alert">{problem}</p>
        {/if}

        <!-- What still needs the user comes first, then what approval writes, then what was settled (REQ-002 AC30, ADR-0083).
             The spec and the sub-tasks are not repeated: one sub-task per rule, so the rules stand for both (AC9); sub-tasks are written with the plan (ADR-d6mj). -->
        {#if refinement.newFeature}
          <div class="panel form">
            <label for="feature-name">Name</label>
            <input id="feature-name" bind:value={featureName} maxlength="255" autocomplete="off" disabled={issueExists} aria-describedby="feature-name-hint" />
            <p class="hint" id="feature-name-hint">The agent named it from the idea; it becomes the summary of the {tracker} issue.</p>
            {#if issueTypes.length > 1}
              <label for="feature-issue-type">Issue type</label>
              <select id="feature-issue-type" bind:value={featureIssueType} disabled={issueExists} aria-describedby="feature-issue-type-hint">
                {#each issueTypes as type (type)}
                  <option value={type}>{type}</option>
                {/each}
              </select>
              <p class="hint" id="feature-issue-type-hint">The approval creates the {tracker} issue as this type; its run type follows from it.</p>
            {/if}
          </div>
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
                  {#each q.alternatives as a, n (n)}<p class="hint">Or: {a.answer}{a.consequence ? ` — ${a.consequence}` : ''}</p>{/each}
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
                    {#each q.alternatives as a, n (n)}
                      <button class="button quiet" type="button" id="alternative-{q.index}-{n}" disabled={busy} onclick={() => resolve(q.index, a.answer)}>
                        Take “{a.answer}”
                      </button>
                    {/each}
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
                      <li class:hidden-example={hiddenOn && example.hidden}>
                        {#if hiddenOn}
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
                        {:else}
                          <Sentence text={example.text} />
                        {/if}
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

        {#if !approved}
          <section class="panel scenario-check" aria-labelledby="scenario-check-heading" id="scenario-check">
            <h3 id="scenario-check-heading">Today's code</h3>
            <label class="refactoring">
              <input type="checkbox" bind:checked={refactoring} disabled={busy} onchange={save} />
              Behaviour must not change (refactoring)
            </label>
            {#if !hiddenOn}
              <p class="hint" id="hidden-off">
                Hidden scenarios are off on this factory: every example is visible, nothing is checked against today's code, no step definitions are written, and the tests
                alone grade the run.
              </p>
            {:else if refinement.scenarioCheck}
              {@const check = refinement.scenarioCheck}
              <p class="hint">
                Checked on <span class="mono">{check.commit.slice(0, 10)}</span>{check.current ? '' : ': the hidden scenarios changed since, so it no longer counts. Check again before approving'}.
              </p>
              <ul>
                {#each check.outcomes as outcome, i (i)}
                  <li>
                    <span class="state" class:filled={outcome.result === 'fails' || outcome.result === 'passes'} class:bad={outcome.result === 'unbound'}>{outcome.scenario}</span>
                    <span class="detail">{checkResultText(outcome, refactoring)}</span>
                    {#if outcome.result === 'unbound' && outcome.message}
                      <span class="check-message">{outcome.message}</span>
                    {/if}
                  </li>
                {/each}
              </ul>
              {#if check.current && unbound.length > 0}
                <!-- What to do about a step the factory could not write, so the draft does not end in a check that is just red (ADR-0081, ADR-phw6). -->
                <div class="unbound-help" id="unbound-help">
                  <p>
                    <strong>A step without a binding checks nothing:</strong> the factory writes the step definitions it can when it checks, but not this one, so the draft cannot be approved
                    yet. Do one of these:
                  </p>
                  <ul>
                    <li><strong>Write again</strong>: the step writer tries once more and the check runs again.</li>
                    <li><strong>Show the example</strong> instead: clear its Hidden box under Rules and scenarios. The agent sees it, and it is no longer checked after the run.</li>
                    <li><strong>Send the draft back</strong> and ask for an example that says what to check in plainer words.</li>
                  </ul>
                </div>
              {/if}
            {:else}
              <p class="hint">
                Approval needs this check. It writes the step definitions the hidden scenarios still need, then runs them on a clean copy of today's code, which takes as long as the tests;
                a draft that would change nothing, or whose scenario has a step without a binding, cannot be approved.{refinement.autoCheck
                  ? ' The factory starts it on its own once the draft has not changed for a moment.'
                  : ''}
              </p>
            {/if}
            {#if hiddenOn && refinement.checkFailure && !checkRunning}
              <!-- REQ-002 AC35: a check nobody pressed for still says why it stopped. -->
              <p class="field-problem" id="check-failure">The last check stopped: {refinement.checkFailure}</p>
            {/if}
            {#if hiddenOn && refinement.acceptanceSteps}
              {@const steps = refinement.acceptanceSteps}
              <!-- Read-only: approving the draft approves them; the pull request adds them with the feature files (REQ-qj87 AC5, AC10). -->
              <div class="generated-steps" id="generated-steps">
                {#if steps.seam.length > 0}
                  <p><strong>Code seam</strong>: the steps call this code, which the change adds (it is in the spec):</p>
                  <ul class="seam">
                    {#each steps.seam as member (member)}
                      <li class="mono">{member}</li>
                    {/each}
                  </ul>
                {/if}
                {#if steps.unwritten.length > 0}
                  <p><strong>Not written</strong>:</p>
                  <ul class="unwritten">
                    {#each steps.unwritten as u, i (i)}
                      <li><span class="mono">{u.step}</span>: {u.reason}</li>
                    {/each}
                  </ul>
                {/if}
                {#if steps.repairs > 0}
                  <p class="hint" id="steps-repaired">{stepsRepairedText(steps.repairs)}</p>
                {/if}
                {#if steps.files.length > 0}
                  <details>
                    <summary>
                      Step definitions ({steps.files.length} {steps.files.length === 1 ? 'file' : 'files'} in <span class="mono">{steps.project}</span>{steps.projectGenerated
                        ? ', a project the factory adds'
                        : ''}){steps.current ? '' : ': written for earlier scenarios'}
                    </summary>
                    {#each steps.files as file (file.fileName)}
                      <h4 class="mono">{file.fileName}</h4>
                      <CodeBlock path={file.fileName} text={file.content} />
                    {/each}
                  </details>
                {:else}
                  <p class="hint">The repository's step definitions bind every step; the factory wrote none.</p>
                {/if}
              </div>
            {/if}
            {#if hiddenOn}
              <div class="check-actions">
                <button class="button quiet" id="check-scenarios" type="button" disabled={busy || checkRunning} onclick={() => checkScenarios()}>
                  {checkRunning ? 'Checking…' : checkLabel}
                </button>
                {#if refinement.acceptanceSteps}
                  <button class="button quiet" id="write-steps-again" type="button" disabled={busy || checkRunning} onclick={writeStepsAgain}>Write again</button>
                {/if}
              </div>
            {/if}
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

        {#if hiddenOn}
          <details class="panel scenarios">
            <summary>Hidden scenarios ({refinement.hiddenScenarios.length}), never sent to {tracker} or an agent</summary>
            {#each refinement.hiddenScenarios as scenario (scenario.fileName)}
              <h3 class="mono">{scenario.fileName}</h3>
              <CodeBlock path={scenario.fileName} text={scenario.content} />
            {/each}
          </details>
        {/if}

        {#if !approved}
          <!-- Stays at the bottom of the window while the draft scrolls, where the answer box was (REQ-002 AC30, ADR-0083). -->
          <div class="approval-bar" id="approval-bar">
            <p class="approval-summary" id="approval-summary">
              <span class="approval-ready" class:met={ready}
                >{readiness}{#if missingTarget}{' '}<a class="approval-goto" id="approval-goto" href="#{missingTarget}">Show me</a>{/if}</span
              >
              <span class="approval-writes">{approvalWrites}</span>
            </p>
            {#if problem}
              <p class="field-problem" role="alert">{problem}</p>
            {:else if refinement.checkFailure && !checkRunning}
              <p class="field-problem">The last check stopped: {refinement.checkFailure}</p>
            {/if}
            <div class="approval-progress" id="approval-progress" role="status" aria-live="polite" hidden={approval === null && !checkRunning}>
              {#if approval}
                <span class="spinner" aria-hidden="true"></span>
                <span class="approval-text">{approval.text}…</span>
              {:else if checkRunning}
                <!-- The check against today's code in progress, from any page or the factory itself (REQ-002 AC35, ADR-mj3n). -->
                <span class="spinner" aria-hidden="true"></span>
                <span class="approval-text" id="check-step"
                  >{run ? `${checkStepText(run)}…` : "Starting the check against today's code…"}{#if run}<span class="check-by">{` · ${checkStartedBy(run)}`}</span>{/if}</span
                >
                {#if run}
                  <span class="tally" id="check-elapsed" aria-label="Time since the check started">{checkElapsed}</span>
                  <button class="button quiet" id="cancel-check" type="button" onclick={cancelCheck}>Cancel</button>
                {/if}
              {/if}
            </div>
            <div class="actions">
              {#if checkDue && !checkRunning}
                <!-- The step in front of approval, where the eye already is (REQ-002 AC22, ADR-k99k); while it runs, the row above shows it (AC35). -->
                <button
                  class="button primary"
                  id="check-scenarios-bar"
                  type="button"
                  title="Runs the hidden scenarios on a clean copy of today's code; it takes as long as the tests"
                  disabled={busy}
                  onclick={() => checkScenarios()}>{checkLabel}</button
                >
              {/if}
              <button class="button {checkDue ? 'quiet' : 'primary'}" id="approve" disabled={!ready || busy || checkRunning} onclick={approve} aria-describedby="approval-summary"
                >{approving ? 'Approving…' : newFeature ? `Approve and create in ${tracker}` : `Approve and write to ${tracker}`}</button
              >
              <button class="button quiet" id="save" disabled={busy} onclick={save}>Save draft</button>
              <button class="button quiet" id="send-back" disabled={busy} onclick={askSendBack}>Send back</button>
            </div>
          </div>
        {/if}
      </section>
    {/if}
    </div>
    <aside class="context" aria-labelledby="context-heading">
      {#if agreed.length > 0 || agreedRules.length > 0}
        <!-- What was accepted, as links that open; the proposals themselves stand in the chat (REQ-002 AC7, ADR-0074). -->
        <section class="agreed" aria-labelledby="agreed-heading" id="agreed">
          <h2 id="agreed-heading">Agreed</h2>
          <ul class="panel agreed-list">
            {#each agreed as item (item.id)}
              <li>
                <details id="agreed-{item.id}">
                  <summary>{item.label}</summary>
                  <p><Sentence text={item.text} /></p>
                </details>
              </li>
            {/each}
            {#if agreedRules.length > 0}
              <li>
                <details id="agreed-rules">
                  <summary>Rules ({agreedRules.length})</summary>
                  <ol class="agreed-rules">
                    {#each agreedRules as rule, r (r)}
                      <li>
                        <strong>{rule.name}</strong>
                        {#if rule.requirement}<p><Sentence text={rule.requirement} /></p>{/if}
                        {#if rule.examples.length > 0}
                          <ul>
                            {#each rule.examples as example, e (e)}
                              <li><Sentence text={example.text} /></li>
                            {/each}
                          </ul>
                        {/if}
                      </li>
                    {/each}
                  </ol>
                </details>
              </li>
            {/if}
          </ul>
        </section>
      {/if}
      {#if research.failed || research.existing.length > 0 || research.changes.length > 0}
        <!-- Two folding lists, what is to change open first; the agent's lines stay short (ADR-0077). -->
        <section class="code-research" aria-labelledby="code-research-heading" id="code-research">
          <h2 id="code-research-heading">In the code today</h2>
          {#if research.existing.length > 0 || research.changes.length > 0}
            <ul class="panel research-list">
              {#if research.changes.length > 0}
                <li>
                  <details id="research-changes" open>
                    <summary>To change <span class="tally">{research.changes.length}</span></summary>
                    <ul>
                      {#each research.changes as line, i (i)}<li>{line}</li>{/each}
                    </ul>
                  </details>
                </li>
              {/if}
              {#if research.existing.length > 0}
                <li>
                  <details id="research-existing">
                    <summary>Already there <span class="tally">{research.existing.length}</span></summary>
                    <ul>
                      {#each research.existing as line, i (i)}<li>{line}</li>{/each}
                    </ul>
                  </details>
                </li>
              {/if}
            </ul>
          {/if}
          <p class="context-hint">{researchNote(research)}</p>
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
        <!-- No button or field here: files are attached in the answer box, issues named in the chat (REQ-037 AC1, AC12, ADR-0074). -->
        <p class="context-hint">
          {answering ? 'Attach files with the paperclip in the answer box, or drop them on the chat.' : 'Drop notes or a design (text, PDF, Word) on the page to add them.'}
          {onGitHub ? 'Issues you name in the chat (a ticket key, owner/repo#12 or an issue link) are added for you.' : 'Jira and GitHub issues you name in the chat are added for you.'}
        </p>
        {#if adding}
          <p class="context-hint" role="status">Adding {adding}{refinement.state === 'Grilling' ? '; the agent asks again with it' : ''}…</p>
        {/if}
        {#if contextProblem}
          <p class="field-problem" role="alert">{contextProblem}</p>
        {/if}
      {/if}
    </aside>

    {#if dragDepth > 0}
      <div class="drop-target" aria-hidden="true"><Icon name="paperclip" /> {answering ? 'Drop to attach to your answer' : 'Drop to add to the context'}</div>
    {/if}
    </div>

    <dialog class="confirm" bind:this={confirmRestart} aria-labelledby="restart-heading">
      <h2 id="restart-heading">Start over?</h2>
      <p>The conversation and the draft of {subject} are cleared, and the agent asks again from the first step. The context stays.</p>
      <p class="dialog-note">If the code, the ticket or the context changed, the agent reads the code again first, which can take a few minutes.</p>
      <div class="actions">
        <button class="button primary" type="button" onclick={restart}>Start over</button>
        <button class="button quiet" type="button" onclick={() => confirmRestart?.close()}>Keep the conversation</button>
      </div>
    </dialog>

    <dialog class="confirm" bind:this={confirmDiscard} aria-labelledby="discard-heading" aria-describedby="discard-text">
      <h2 id="discard-heading">Discard this refinement?</h2>
      <p id="discard-text">
        {#if newFeature}
          The new feature, its conversation, its draft and its context are deleted. Nothing is written to {tracker}. This cannot be undone.
        {:else}
          The conversation, the draft and the context of {subject} are deleted, and {subject} shows as not refined again. Nothing is written to {tracker}. This cannot be undone.
        {/if}
      </p>
      {#if discardProblem}
        <p class="field-problem" id="discard-problem" role="alert">{discardProblem}</p>
      {/if}
      <div class="actions">
        <button class="button destructive" type="button" id="confirm-discard" disabled={busy} onclick={discard}>{busy ? 'Discarding…' : 'Discard'}</button>
        <button class="button quiet" type="button" onclick={() => confirmDiscard?.close()}>Keep it</button>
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
