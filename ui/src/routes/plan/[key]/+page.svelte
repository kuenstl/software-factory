<script lang="ts">
  import { page } from '$app/state';
  import { subIssuesText, subTaskWord, trackerName } from '#lib/tracker.ts';
  // Jira or GitHub Issues (REQ-039 AC10).
  const tracker = $derived(trackerName(page.data.me));
  import { invalidateAll } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import Breadcrumb from '#lib/components/Breadcrumb.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import IssueKey from '#lib/components/IssueKey.svelte';
  import Sentence from '#lib/components/Sentence.svelte';
  import PlanText from '#lib/components/PlanText.svelte';
  import TaskCheck from '#lib/components/TaskCheck.svelte';
  import { lines } from '#lib/format.ts';
  import { FOLD_TASKS_ABOVE, WRITING_STEPS, checkSummary, elapsedText, fileName, highestRisk, stepText, taskNeedsLook, withdrawText, writingStepDone } from '#lib/plan.ts';
  import { base } from '#lib/paths.ts';
  import { runStateClass } from '#lib/format.ts';
  import type { Plan, PlanStart, PlanWriting, RiskTier, TaskSize } from '#lib/types.ts';
  import { tick, untrack } from 'svelte';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const view = $derived(data.view);
  const ticket = $derived(view.ticket);

  /** A task as the page edits it: files one per line. */
  interface TaskDraft {
    title: string;
    files: string;
    rules: number[];
    check: string;
    size: TaskSize;
    /** The saved task's risk tier; a task added on the page has none until it is saved. */
    risk?: RiskTier;
    /** The file that set the tier and its zone's reason (REQ-034 AC13). */
    riskFile?: string | null;
    riskReason?: string | null;
  }

  /** The write the page waits on; only its own button says so (REQ-034 AC14). */
  type Action = 'write' | 'save' | 'split' | 'answer' | 'approve' | 'start' | 'runType' | 'unapprove';

  let plan = $state<Plan | null>(null);
  let tasks = $state<TaskDraft[]>([]);
  let risks = $state('');
  let rollback = $state('');
  let outOfScope = $state('');
  let openQuestions = $state('');
  // The answer typed under each open question; the refinement is approved, so it is answered here (REQ-034 AC7).
  let answers = $state<string[]>([]);
  // The open question whose Answer is running.
  let answering = $state<number | null>(null);
  let problem = $state<string | null>(null);
  // Why the plan's run did not start after "Approve and start" or "Start run" (REQ-003 AC1).
  let startProblems = $state<string[]>([]);
  let busy = $state<Action | null>(null);
  // The task whose Split is running.
  let splitting = $state<number | null>(null);
  // Said after a person cancelled writing: not a problem, so not an alert.
  let cancelled = $state<string | null>(null);
  // The write this page started, shown at once until the backend reports its step (REQ-034 AC12).
  let started = $state<PlanWriting | null>(null);
  let now = $state(Date.now());
  // Cancel was clicked: the write's refusal is the answer, not a problem.
  let cancelling = $state(false);
  // The one task open for editing, and whether the four texts are; everything else reads as text (REQ-034 AC5).
  let editing = $state<number | null>(null);
  let editingNotes = $state(false);
  // Which tasks show their facts: a long plan starts folded, except the tasks that fail a check (REQ-034 AC5).
  let unfolded = $state<boolean[]>([]);
  const allUnfolded = $derived(unfolded.every((o) => o));

  const sizes: TaskSize[] = ['S', 'M', 'L'];
  const sizeText: Record<TaskSize, string> = { S: 'a few lines', M: 'one context window, one commit', L: 'too big, split it' };

  // The page's own copy of the plan; a new load replaces it, a live update that leaves it as it was
  // keeps what is being typed (REQ-030 AC6).
  let shown: string | undefined;
  $effect.pre(() => {
    const loaded = data.view.plan;
    const json = JSON.stringify([data.view.ticket.key, loaded]);
    if (json !== shown) {
      shown = json;
      untrack(() => show(loaded));
    }
  });

  const writing = $derived(view.writing ?? started);
  // Nothing is changed while a plan is written, on this page or another one.
  const locked = $derived(busy !== null || writing !== null);
  const elapsed = $derived(writing ? elapsedText(now - Date.parse(writing.startedAt)) : '');
  const highest = $derived(highestRisk(tasks));

  // The time since writing started, once a second while a plan is written.
  $effect(() => {
    if (writing === null) {
      return;
    }

    now = Date.now();
    const timer = setInterval(() => (now = Date.now()), 1000);
    return () => clearInterval(timer);
  });

  const approved = $derived(plan?.state === 'Approved');
  const met = $derived(plan?.checks.filter((c) => c.met).length ?? 0);
  const passes = $derived(plan !== null && met === plan.checks.length);
  const edited = $derived(plan !== null && JSON.stringify(draft()) !== JSON.stringify(draftOf(plan)));
  const headline = $derived(
    !view.specApproved
      ? 'No approved spec'
      : writing !== null
        ? 'Writing plan…'
        : plan === null
          ? 'Not planned'
          : approved
            ? 'Approved'
            : `${met} of ${plan.checks.length} checks met`
  );

  function show(next: Plan | null) {
    plan = next;
    problem = null;
    editing = null;
    editingNotes = false;
    tasks =
      next?.tasks.map((t) => ({ title: t.title, files: t.files.join('\n'), rules: [...t.rules], check: t.check, size: t.size, risk: t.risk, riskFile: t.riskFile, riskReason: t.riskReason })) ?? [];
    risks = next?.risks ?? '';
    rollback = next?.rollback ?? '';
    outOfScope = next?.outOfScope ?? '';
    openQuestions = next?.openQuestions.join('\n') ?? '';
    answers = (next?.openQuestions ?? []).map(() => '');
    const ruleCount = untrack(() => view.rules.length);
    unfolded = (next?.tasks ?? []).map((t) => (next?.tasks.length ?? 0) <= FOLD_TASKS_ABOVE || taskNeedsLook(t, ruleCount));
  }

  function foldAll(fold: boolean) {
    unfolded = tasks.map(() => !fold);
  }

  function draftOf(p: Plan) {
    return {
      tasks: p.tasks.map((t) => ({ title: t.title, files: t.files, rules: t.rules, check: t.check, size: t.size })),
      risks: p.risks,
      rollback: p.rollback,
      outOfScope: p.outOfScope,
      openQuestions: p.openQuestions
    };
  }

  function draft() {
    return {
      tasks: tasks.map((t) => ({ title: t.title.trim(), files: lines(t.files), rules: [...t.rules].sort((a, b) => a - b), check: t.check.trim(), size: t.size })),
      risks: risks.trim(),
      rollback: rollback.trim(),
      outOfScope: outOfScope.trim(),
      openQuestions: lines(openQuestions)
    };
  }

  /** Runs a write; reloads the page when it was done, else shows why not. Only `action`'s button says it runs. */
  async function write(action: Action, run: () => Promise<unknown>) {
    busy = action;
    problem = null;
    cancelled = null;
    const refused = await attempt(run);
    if (refused === null) {
      shown = undefined;
      await invalidateAll();
    }

    problem = refused;
    busy = null;
  }

  const id = () => plan!.id;
  const save = () => send('PUT', `/plans/${id()}`, draft());

  /** Writes the plan, or writes it again; the progress panel shows its steps until it is done (REQ-034 AC12). */
  async function writePlan(again: boolean) {
    busy = 'write';
    problem = null;
    cancelled = null;
    // Research is the first step; a write that waits for another one hears so from the backend at once.
    started = { step: 'Research', startedAt: new Date().toISOString(), startedBy: page.data.me?.user ?? '', again };
    await tick();
    document.getElementById('writing')?.focus();
    const refused = await attempt(() => send('POST', `/plans/${encodeURIComponent(ticket.key)}/write${again ? '?again=true' : ''}`));
    shown = undefined;
    await invalidateAll();
    // A cancel this page asked for is the answer it expected, not a problem.
    if (cancelling) {
      cancelled = refused;
    } else {
      problem = refused;
    }

    started = null;
    cancelling = false;
    busy = null;
  }

  /** Stops the agent; the write in progress, on this page or another, ends with a refusal that says so. */
  async function cancelWrite() {
    cancelling = true;
    const refused = await attempt(() => send('POST', `/plans/${encodeURIComponent(ticket.key)}/write/cancel`));
    if (busy !== 'write') {
      // Another page started the write: its refusal goes there; this page reads the plan again.
      cancelling = false;
      problem = refused;
      await invalidateAll();
    }
  }

  const saveDraft = () => write('save', save);
  async function split(index: number) {
    splitting = index;
    await write('split', async () => {
      if (edited) {
        await save();
      }

      await send('POST', `/plans/${id()}/tasks/${index + 1}/split`);
    });
    splitting = null;
  }
  /** Answers an open question; it becomes a decision of the plan (REQ-034 AC7). */
  async function answerQuestion(index: number) {
    answering = index;
    await write('answer', async () => {
      if (edited) {
        await save();
      }

      await send('POST', `/plans/${id()}/questions/${index + 1}/answer`, { answer: answers[index] ?? '' });
    });
    answering = null;
  }

  /** Approving starts the plan's run at once (ADR-0051); a refused start says why. */
  const approve = () =>
    write('approve', async () => {
      if (edited) {
        await save();
      }

      startProblems = (await send<PlanStart>('POST', `/plans/${id()}/approve`)).problems;
    });
  /** Makes the approved plan a draft again, e.g. to answer an open question noticed after approval (REQ-034 AC18, ADR-ky3x). */
  const unapprove = () =>
    write('unapprove', async () => {
      startProblems = [];
      await send('POST', `/plans/${id()}/unapprove`);
    });
  const startRun = () => write('start', async () => (startProblems = (await send<PlanStart>('POST', `/plans/${id()}/start`)).problems));
  const chooseRunType = (runType: string) =>
    write('runType', async () => {
      if (edited) {
        await save();
      }

      await send('PUT', `/plans/${id()}/run-type`, { runType });
    });

  // The run-type list opens on Change, so the panel reads as one line (REQ-034 AC15).
  let choosingRunType = $state(false);
  async function openRunTypes() {
    choosingRunType = true;
    await tick();
    document.getElementById('run-type-choice')?.focus();
  }

  async function closeRunTypes() {
    choosingRunType = false;
    await tick();
    document.getElementById('change-run-type')?.focus();
  }

  // What the approval bar says: whether the plan is ready, and what approving starts (REQ-034 AC15).
  const readiness = $derived.by(() => {
    if (plan === null) {
      return '';
    }

    if (edited) {
      return 'Unsaved changes: save the draft to check them';
    }

    const total = plan.checks.length;
    const first = plan.checks.find((c) => !c.met);
    return first === undefined ? `Ready to approve: ${met} of ${total} checks met` : `${met} of ${total} checks met · Not met: ${first.label}`;
  });
  const approvalStarts = $derived(
    `Starts ${plan?.runType ?? ''} · ${tasks.length} ${tasks.length === 1 ? 'task' : 'tasks'} · ${highest ?? 'Low'} risk`
  );
  // What approval writes to the tracker first (REQ-034 AC16, ADR-d6mj); of the saved plan, like the checks.
  const approvalWrites = $derived(plan ? subIssuesText(plan.subIssues, tracker) : '');
  const writtenSubIssues = $derived(plan?.subIssues.items.filter((s) => s.key !== null && !s.noLongerInPlan) ?? []);
  // Written by an earlier approval for tasks the plan no longer has; left in the tracker (REQ-034 AC18, ADR-v4w9).
  const oldSubIssues = $derived(plan?.subIssues.items.filter((s) => s.noLongerInPlan) ?? []);
  // What "Withdraw approval" does, said before it is clicked (REQ-034 AC18).
  const withdrawHint = $derived(plan ? withdrawText(plan.run, writtenSubIssues.length, subTaskWord(tracker), tracker) : '');

  // The run type in words: what it does, and the Jira issue type that picked it.
  const runType = $derived(view.runTypes.find((t) => t.name === plan?.runType));
  const fromIssueType = $derived(
    ticket.issueType !== '' && runType?.issueTypes.some((i) => i.toLowerCase() === ticket.issueType.toLowerCase())
  );

  function toggleRule(task: TaskDraft, rule: number, on: boolean) {
    task.rules = on ? [...task.rules, rule] : task.rules.filter((r) => r !== rule);
  }

  function addTask() {
    tasks.push({ title: '', files: '', rules: [], check: '', size: 'S' });
    unfolded.push(true);
    void openTask(tasks.length - 1);
  }

  /** Opens one task as a form and puts the keyboard in its title. */
  async function openTask(index: number) {
    editing = index;
    unfolded[index] = true;
    await tick();
    document.getElementById(`task-title-${index}`)?.focus();
  }

  /** Closes the form and gives the keyboard back to the task's Edit button. */
  async function closeTask(index: number) {
    editing = null;
    await tick();
    document.getElementById(`edit-task-${index}`)?.focus();
  }

  async function openNotes() {
    editingNotes = true;
    await tick();
    document.getElementById('risks')?.focus();
  }

  async function closeNotes() {
    editingNotes = false;
    await tick();
    document.getElementById('edit-notes')?.focus();
  }

  function removeTask(index: number) {
    tasks.splice(index, 1);
    unfolded.splice(index, 1);
    editing = null;
  }
</script>

<svelte:head><title>Plan {ticket.key} · Software Factory</title></svelte:head>

<header class="page-head">
  <Breadcrumb section="plan" current={ticket.key} />
  <div class="page-title">
    <h1>Plan <IssueKey key={ticket.key} url={ticket.url} {tracker} /></h1>
    <span class="tally" id="plan-state">{headline}</span>
  </div>
  <p class="lead">{ticket.summary}</p>
</header>

{#if !view.specApproved}
  <p class="notice">
    <Icon name="alert" />
    <span><strong>No approved spec:</strong> a plan starts from an approved spec. <a href="{base()}/refinement/{encodeURIComponent(ticket.key)}">Refine {ticket.key}</a> first.</span>
  </p>
{:else}
  <section class="panel plan-spec" aria-labelledby="spec-heading">
    <div class="section-head">
      <h2 id="spec-heading">Approved spec</h2>
      <a class="button quiet" href="{base()}/refinement/{encodeURIComponent(ticket.key)}">Refinement</a>
    </div>
    <ol class="plan-rules" id="rules">
      {#each view.rules as rule, i (i)}
        {@const requirement = view.requirements?.[i] ?? ''}
        <li>
          <span class="rule-number">Rule {i + 1}</span> {rule}
          {#if requirement}<p class="ears"><Sentence text={requirement} /></p>{/if}
        </li>
      {/each}
    </ol>
  </section>

  {#snippet progress(current: PlanWriting)}
    <section class="panel writing" id="writing" tabindex="-1" aria-labelledby="writing-heading" aria-busy="true">
      <div class="writing-head">
        <span class="spinner" aria-hidden="true"></span>
        <h2 id="writing-heading">{current.again ? 'Writing the plan again' : 'Writing the plan'}</h2>
        <span class="tally" id="writing-elapsed" aria-label="Time since writing started">{elapsed}</span>
      </div>
      <p class="writing-step" role="status" aria-live="polite">
        {#if current.step === 'Waiting'}
          {stepText('Waiting')}…
        {:else}
          Step {WRITING_STEPS.indexOf(current.step) + 1} of {WRITING_STEPS.length}: {stepText(current.step)}…
        {/if}
      </p>
      <ol class="steps writing-steps" aria-label="Steps">
        {#each WRITING_STEPS as step, i (step)}
          <li class="state" class:filled={writingStepDone(current.step, step)} class:current={current.step === step}>{i + 1}. {stepText(step)}</li>
        {/each}
      </ol>
      <p class="hint">
        Each step is a fresh agent session and can take a few minutes. {current.again ? 'The draft below stays until the new plan replaces it.' : ''}
        You can leave this page; the plan is written anyway.
      </p>
      <div class="actions">
        <button class="button quiet" id="cancel-write" disabled={cancelling} onclick={cancelWrite}>{cancelling ? 'Cancelling…' : 'Cancel'}</button>
      </div>
    </section>
  {/snippet}

  {#if cancelled}
    <p class="notice" id="write-cancelled"><Icon name="check" /><span>{cancelled}</span></p>
  {/if}

  {#if plan === null}
    {#if writing}
      {@render progress(writing)}
    {:else}
      <section class="panel form" aria-label="Write plan">
        <p>The agent researches the code first, then plans the tasks, each in a fresh session. It gets the spec and its rules, never the hidden scenarios, and finds the files to change in the code itself.</p>
        {#if problem ?? view.writeFailure}
          <p class="field-problem" role="alert">{problem ?? view.writeFailure}</p>
        {/if}
        <div class="actions">
          <button class="button primary" id="write" disabled={locked} onclick={() => writePlan(false)}>Write plan</button>
        </div>
      </section>
    {/if}
  {:else}
    {#if writing}
      {@render progress(writing)}
    {:else if view.writeFailure && !problem}
      <p class="field-problem" role="alert" id="write-failure">{view.writeFailure}</p>
    {/if}

    <div class="plan-draft" class:stale={writing !== null} inert={writing !== null} aria-busy={writing !== null}>
      <details class="panel scenarios research" open>
        <summary>Research findings</summary>
        {#if plan.research.trim()}
          <PlanText id="research" text={plan.research} />
        {:else}
          <p class="missing">No research findings.</p>
        {/if}
      </details>

      <section class="plan-section" aria-labelledby="tasks-heading">
        <div class="section-head">
          <h2 id="tasks-heading">Tasks</h2>
          <span class="tally">{tasks.length} {tasks.length === 1 ? 'task' : 'tasks'}</span>
          {#if tasks.length > 1}
            <button class="button quiet fold-all" id="fold-all" onclick={() => foldAll(allUnfolded)}>{allUnfolded ? 'Fold all' : 'Open all'}</button>
          {/if}
        </div>
        <ol class="plan-tasks panel" id="tasks">
          {#each tasks as task, i (i)}
            {@const risk = task.risk}
            {@const files = lines(task.files)}
            <li class="task" class:editing={editing === i}>
              <div class="task-head">
                <span class="task-number">{i + 1}</span>
                {#if editing === i}
                  <label class="sr-only" for="task-title-{i}">Title of task {i + 1}</label>
                  <input id="task-title-{i}" class="task-title-input" placeholder="Title" bind:value={task.title} />
                  <label class="sr-only" for="task-size-{i}">Size of task {i + 1}</label>
                  <select id="task-size-{i}" class="task-size-input" bind:value={task.size}>
                    {#each sizes as size (size)}
                      <option value={size}>{size}: {sizeText[size]}</option>
                    {/each}
                  </select>
                {:else}
                  <button class="task-toggle" id="task-toggle-{i}" aria-expanded={unfolded[i] ?? true} aria-controls="task-body-{i}" onclick={() => (unfolded[i] = !(unfolded[i] ?? true))}>
                    <span class="chevron" aria-hidden="true"><Icon name="chevron-right" /></span>
                    <span class="task-title" class:missing={task.title.trim() === ''}>{task.title.trim() || 'No title'}</span>
                  </button>
                  <span class="task-meta">
                    <span class="size-label" class:bad={task.size === 'L'} title="{task.size}: {sizeText[task.size]}">{task.size}</span>
                    {#if risk}
                      <span class="task-risk tier-{risk.toLowerCase()}">
                        <span class="tier">{#if risk === 'High'}<Icon name="alert" />{/if}{risk} risk</span>
                      </span>
                    {/if}
                  </span>
                {/if}
              </div>

              {#if editing === i}
                <div class="task-edit">
                  <label for="task-check-{i}">Test or check</label>
                  <textarea id="task-check-{i}" rows={Math.max(2, task.check.split('\n').length)} bind:value={task.check}></textarea>
                  <p class="hint">Name the test, or the command and its result. Markdown: lists, <code>`code`</code>.</p>

                  <label for="task-files-{i}">Files, one per line</label>
                  <textarea id="task-files-{i}" rows={Math.max(2, task.files.split('\n').length)} class="mono" bind:value={task.files}></textarea>

                  <fieldset class="rule-choices">
                    <legend>Rules it covers</legend>
                    {#each view.rules as rule, r (r)}
                      <label class="rule-choice" title={rule}>
                        <input type="checkbox" checked={task.rules.includes(r + 1)} onchange={(e) => toggleRule(task, r + 1, e.currentTarget.checked)} />
                        <span>Rule {r + 1}</span>
                      </label>
                    {/each}
                  </fieldset>

                  <div class="actions">
                    <button class="button quiet" onclick={() => closeTask(i)}>Done</button>
                  </div>
                </div>
              {:else if !(unfolded[i] ?? true)}
                <p class="task-summary" id="task-body-{i}">
                  <span class="task-summary-check">{checkSummary(task.check)}</span>
                  <span class="detail">· {files.length} {files.length === 1 ? 'file' : 'files'}</span>
                </p>
              {:else}
                <dl class="task-facts" id="task-body-{i}">
                  <dt>Check</dt>
                  <dd class:missing={task.check.trim() === ''}>
                    {#if task.check.trim() === ''}No test or check{:else}<TaskCheck text={task.check} />{/if}
                  </dd>
                  <dt>Rules</dt>
                  <dd>
                    {#if task.rules.length === 0}
                      <span class="missing">No rule</span>
                    {:else}
                      <span class="rule-chips">
                        {#each [...new Set(task.rules)].sort((a, b) => a - b) as rule (rule)}
                          <span class="rule-chip" title={view.rules[rule - 1] ?? 'Not a rule of the spec'} class:bad={view.rules[rule - 1] === undefined}>Rule {rule}</span>
                        {/each}
                      </span>
                    {/if}
                  </dd>
                  <dt>Files</dt>
                  <dd>
                    {#if files.length === 0}
                      <span class="missing">No file</span>
                    {:else}
                      <ul class="task-files">
                        {#each files as file, f (f)}
                          <li>{file}</li>
                        {/each}
                      </ul>
                    {/if}
                  </dd>
                  {#if risk}
                    <dt>Risk</dt>
                    <dd class="risk-why">
                      {#if task.riskReason && task.riskFile}
                        {task.riskReason.replace(/\.$/, '')} · <code>{fileName(task.riskFile)}</code>
                      {:else}
                        No file is in a risk zone
                      {/if}
                    </dd>
                  {/if}
                </dl>
                {#if !approved}
                  <div class="task-actions">
                    <button class="button quiet" id="edit-task-{i}" disabled={locked} onclick={() => openTask(i)} aria-label="Edit task {i + 1}">Edit</button>
                    <button class="button quiet" disabled={locked} onclick={() => removeTask(i)} aria-label="Remove task {i + 1}">Remove</button>
                    {#if task.size === 'L'}
                      <!-- Only an L task fails check 3, so only it needs the agent's split (REQ-034 AC6). -->
                      <button class="button quiet" disabled={locked || plan.tasks[i] === undefined} onclick={() => split(i)} aria-label="Split task {i + 1}"
                        >{busy === 'split' && splitting === i ? 'Splitting…' : 'Split'}</button
                      >
                    {/if}
                  </div>
                {/if}
              {/if}
            </li>
          {/each}
        </ol>
        {#if !approved}
          <div class="actions">
            <button class="button quiet" id="add-task" disabled={locked} onclick={addTask}>Add task</button>
          </div>
        {/if}
      </section>

      <section class="panel form plan-notes" aria-labelledby="notes-heading">
        <div class="section-head">
          <h2 id="notes-heading">Risk and scope</h2>
          {#if !approved && !editingNotes}
            <button class="button quiet" id="edit-notes" disabled={locked} onclick={openNotes}>Edit</button>
          {/if}
        </div>
        {#if editingNotes}
          <label for="risks">Risk</label>
          <textarea id="risks" rows="3" bind:value={risks}></textarea>

          <label for="rollback">Rollback</label>
          <textarea id="rollback" rows="2" bind:value={rollback}></textarea>

          <label for="out-of-scope">Out of scope</label>
          <textarea id="out-of-scope" rows="2" bind:value={outOfScope}></textarea>

          <label for="open-questions">Open questions, one per line</label>
          <textarea id="open-questions" rows="2" bind:value={openQuestions}></textarea>
          <p class="hint">Risk, rollback and out of scope take Markdown: lists, <code>`code`</code>, **bold**.</p>
          <div class="actions">
            <button class="button quiet" onclick={closeNotes}>Done</button>
          </div>
        {:else}
          <div class="risk-notice tier-{(highest ?? 'low').toLowerCase()}" id="risk">
            <p class="risk-notice-head">
              <span class="tier">{#if highest === 'High'}<Icon name="alert" />{/if}{highest ?? 'Low'} risk</span>
              <span class="detail">the highest risk of the tasks</span>
            </p>
            {#if risks.trim()}
              <PlanText text={risks} />
            {:else}
              <p class="missing">Risk not written</p>
            {/if}
          </div>
          <dl class="plan-notes-list">
            <dt>Rollback</dt>
            <dd class:missing={rollback.trim() === ''}>{#if rollback.trim()}<PlanText text={rollback} />{:else}Not written{/if}</dd>
            <dt>Out of scope</dt>
            <dd class:missing={outOfScope.trim() === ''}>{#if outOfScope.trim()}<PlanText text={outOfScope} />{:else}Not written{/if}</dd>
            <dt>Open questions</dt>
            <dd>
              {#if lines(openQuestions).length === 0}
                None
              {:else}
                <ul class="open-list">
                  {#each lines(openQuestions) as question, q (q)}
                    <li class="open-question">
                      <span class="missing">{question}</span>
                      {#if !approved}
                        <div class="answer-row">
                          <label class="sr-only" for="answer-{q}">Answer to: {question}</label>
                          <textarea id="answer-{q}" rows="1" placeholder="Your answer" disabled={locked} bind:value={answers[q]}></textarea>
                          <button class="button quiet" id="answer-button-{q}" disabled={locked || (answers[q] ?? '').trim() === ''} onclick={() => answerQuestion(q)}
                            >{busy === 'answer' && answering === q ? 'Answering…' : 'Answer'}</button
                          >
                        </div>
                      {/if}
                    </li>
                  {/each}
                </ul>
              {/if}
            </dd>
            {#if plan.decisions.length > 0}
              <dt>Decisions</dt>
              <dd>
                <ul class="open-list" id="decisions">
                  {#each plan.decisions as decision, d (d)}
                    <li>{decision.question} <span class="detail">Answered by {decision.answeredBy}:</span> {decision.answer}</li>
                  {/each}
                </ul>
              </dd>
            {/if}
          </dl>
        {/if}
        {#if !approved && lines(openQuestions).length > 0}
          <p class="hint">
            The spec is approved, so answer each open question here: the answer becomes a decision of the plan the run works from. If an answer changes the
            spec, <a href="{base()}/refinement/{encodeURIComponent(ticket.key)}">refine the ticket again</a>.
          </p>
        {/if}
      </section>

      <section class="plan-section" aria-labelledby="review-heading">
        <div class="section-head">
          <h2 id="review-heading">Plan review</h2>
          {#if approved}
            <span class="state filled">Approved by {plan.approvedBy}</span>
          {/if}
        </div>
        <!-- Five rows of "Met" say one thing: all met folds to one line; a check not met keeps it open (REQ-034 AC15). -->
        <details class="panel checks-fold" id="checks-fold" open={!passes}>
          <summary>
            <span class="state" class:filled={passes} class:bad={!passes}>{met} of {plan.checks.length} checks met</span>
          </summary>
          <ol class="plan-checks" id="checks" aria-label="Five checks">
            {#each plan.checks as check (check.number)}
              <li>
                <div class="check-head">
                  <span class="check-label"><span class="rule-number">{check.number}</span>{check.label}</span>
                  <span class="state" class:filled={check.met} class:bad={!check.met}>{check.met ? 'Met' : 'Not met'}</span>
                </div>
                {#if check.problems.length > 0}
                  <ul class="check-problems">
                    {#each check.problems as text, i (i)}
                      <li>{text}</li>
                    {/each}
                  </ul>
                {/if}
              </li>
            {/each}
          </ol>
        </details>
        {#if edited && !approved}
          <p class="hint">The checks are of the saved plan. Save the draft to check your changes.</p>
        {/if}
      </section>

      <section class="panel form plan-run" aria-labelledby="run-heading" id="plan-run">
        <div class="section-head">
          <h2 id="run-heading">Run</h2>
          {#if plan.run}
            <span class="state {runStateClass(plan.run.status)}" id="run-state">Run {plan.run.id} · {plan.run.status}</span>
          {/if}
        </div>
        <div class="run-type-line">
          <p id="run-type">
            <strong>{runType?.description ?? plan.runType}</strong>
            <span class="detail"><span class="mono">{plan.runType}</span>{#if fromIssueType} · from {tracker} type {ticket.issueType}{/if}</span>
          </p>
          {#if !approved && !choosingRunType}
            <button class="button quiet" id="change-run-type" disabled={locked} onclick={openRunTypes}>Change</button>
          {/if}
        </div>
        {#if !approved}
          {#if choosingRunType}
            <label for="run-type-choice">Another run type</label>
            <select id="run-type-choice" value={plan.runType} disabled={locked} onchange={(e) => chooseRunType(e.currentTarget.value)}>
              {#each view.runTypes as type (type.name)}
                <option value={type.name}>{type.description}</option>
              {/each}
            </select>
            <div class="actions">
              <button class="button quiet" onclick={closeRunTypes}>Done</button>
            </div>
          {/if}
          <p class="hint">Approving the plan starts this run at once. The executor gets the plan as <code>plan.md</code> and implements it task by task.</p>
        {:else if plan.run}
          <p class="notice">
            <Icon name="check" />
            <span><strong>Started:</strong> the run implements this plan task by task. <a href="{base()}/implementation">Follow it on Implementation</a>.</span>
          </p>
        {:else}
          {#if startProblems.length > 0}
            <ul class="problems" role="alert">
              {#each startProblems as text, i (i)}
                <li>{text}</li>
              {/each}
            </ul>
          {:else}
            <p class="hint">The plan is approved, but its run has not started.</p>
          {/if}
          <div class="actions">
            <button class="button primary" id="start-run" disabled={locked} onclick={startRun}>{busy === 'start' ? 'Starting…' : 'Start run'}</button>
          </div>
        {/if}
        {#if approved}
          <!-- The sub-issues approval wrote under the ticket, or why none (REQ-034 AC16, ADR-d6mj). -->
          {#if writtenSubIssues.length > 0}
            <h3 class="sub-issues-heading" id="sub-issues-heading">{subTaskWord(tracker)[0].toUpperCase() + subTaskWord(tracker).slice(1)}s in {tracker}</h3>
            <ul class="sub-issues" id="sub-issues" aria-labelledby="sub-issues-heading">
              {#each writtenSubIssues as issue (issue.key)}
                <li><span class="mono">{issue.key}</span> <span>{issue.summary}</span></li>
              {/each}
            </ul>
          {:else}
            <p class="hint" id="sub-issues">{subIssuesText(plan.subIssues, tracker)}.</p>
          {/if}
          {#if oldSubIssues.length > 0}
            <h3 class="sub-issues-heading" id="old-sub-issues-heading">No longer in the plan</h3>
            <p class="hint">An earlier approval wrote these for tasks the plan no longer has. They stay in {tracker}; close them there if they are not needed.</p>
            <ul class="sub-issues" id="old-sub-issues" aria-labelledby="old-sub-issues-heading">
              {#each oldSubIssues as issue (issue.key)}
                <li><span class="mono">{issue.key}</span> <span>{issue.summary}</span></li>
              {/each}
            </ul>
          {/if}
          <!-- An approval can be withdrawn while the run has not started, e.g. to answer a new open question (REQ-034 AC18, ADR-ky3x). -->
          <p class="hint" id="withdraw-hint">{withdrawHint}</p>
          {#if problem}
            <p class="field-problem" role="alert">{problem}</p>
          {/if}
          <div class="actions">
            <button class="button quiet" id="unapprove" disabled={locked || plan.run?.status === 'Running'} onclick={unapprove} aria-describedby="withdraw-hint"
              >{busy === 'unapprove' ? 'Withdrawing…' : 'Withdraw approval'}</button
            >
          </div>
        {/if}
      </section>

      {#if !approved}
        <!-- The next step stays at the bottom of the window, as on the refinement page (REQ-034 AC15, ADR-b25v). -->
        <div class="approval-bar" id="approval-bar">
          <p class="approval-summary" id="approval-summary">
            <span class="approval-ready" class:met={passes && !edited}>{readiness}</span>
            <span class="approval-writes">{approvalStarts}</span>
            <span class="approval-writes" id="approval-sub-issues">{approvalWrites}</span>
          </p>
          <div class="actions">
            <button class={edited ? 'button quiet' : 'button primary'} id="approve" disabled={!passes || edited || locked} onclick={approve} aria-describedby="approval-summary"
              >{busy === 'approve' ? 'Starting…' : 'Approve and start'}</button
            >
            <button class={edited ? 'button primary' : 'button quiet'} id="save" disabled={!edited || locked} onclick={saveDraft}>{busy === 'save' ? 'Saving…' : 'Save draft'}</button>
            <button class="button quiet" id="write-again" disabled={locked} onclick={() => writePlan(true)}>{busy === 'write' ? 'Writing…' : 'Write plan again'}</button>
            <span class="save-state" id="save-state" aria-live="polite">{edited ? 'Unsaved changes' : 'No unsaved changes'}</span>
          </div>
          {#if problem}
            <p class="field-problem" role="alert">{problem}</p>
          {/if}
        </div>
      {/if}
    </div>
  {/if}
{/if}
