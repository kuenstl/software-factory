<script lang="ts">
  import { page } from '$app/state';
  import { trackerName } from '#lib/tracker.ts';
  // Jira or GitHub Issues (REQ-039 AC10).
  const tracker = $derived(trackerName(page.data.me));
  import { invalidateAll } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import Icon from '#lib/components/Icon.svelte';
  import Sentence from '#lib/components/Sentence.svelte';
  import { lines } from '#lib/format.ts';
  import { base } from '#lib/paths.ts';
  import { runStateClass } from '#lib/format.ts';
  import type { Plan, PlanStart, RiskTier, TaskSize } from '#lib/types.ts';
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
  }

  let plan = $state<Plan | null>(null);
  let tasks = $state<TaskDraft[]>([]);
  let risks = $state('');
  let rollback = $state('');
  let outOfScope = $state('');
  let openQuestions = $state('');
  let problem = $state<string | null>(null);
  // Why the plan's run did not start after "Approve and start" or "Start run" (REQ-003 AC1).
  let startProblems = $state<string[]>([]);
  let busy = $state(false);
  // The one task open for editing, and whether the four texts are; everything else reads as text (REQ-034 AC5).
  let editing = $state<number | null>(null);
  let editingNotes = $state(false);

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

  const approved = $derived(plan?.state === 'Approved');
  const met = $derived(plan?.checks.filter((c) => c.met).length ?? 0);
  const passes = $derived(plan !== null && met === plan.checks.length);
  const edited = $derived(plan !== null && JSON.stringify(draft()) !== JSON.stringify(draftOf(plan)));
  const headline = $derived(
    !view.specApproved ? 'No approved spec' : plan === null ? 'Not planned' : approved ? 'Approved' : `${met} of ${plan.checks.length} checks met`
  );

  function show(next: Plan | null) {
    plan = next;
    problem = null;
    editing = null;
    editingNotes = false;
    tasks = next?.tasks.map((t) => ({ title: t.title, files: t.files.join('\n'), rules: [...t.rules], check: t.check, size: t.size, risk: t.risk })) ?? [];
    risks = next?.risks ?? '';
    rollback = next?.rollback ?? '';
    outOfScope = next?.outOfScope ?? '';
    openQuestions = next?.openQuestions.join('\n') ?? '';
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

  /** Runs a write; reloads the page when it was done, else shows why not. */
  async function write(action: () => Promise<unknown>) {
    busy = true;
    problem = null;
    const refused = await attempt(action);
    if (refused === null) {
      shown = undefined;
      await invalidateAll();
    }

    problem = refused;
    busy = false;
  }

  const id = () => plan!.id;
  const save = () => send('PUT', `/plans/${id()}`, draft());
  const writePlan = (again: boolean) => write(() => send('POST', `/plans/${encodeURIComponent(ticket.key)}/write${again ? '?again=true' : ''}`));
  const saveDraft = () => write(save);
  const split = (index: number) =>
    write(async () => {
      if (edited) {
        await save();
      }

      await send('POST', `/plans/${id()}/tasks/${index + 1}/split`);
    });
  /** Approving starts the plan's run at once (ADR-0051); a refused start says why. */
  const approve = () =>
    write(async () => {
      if (edited) {
        await save();
      }

      startProblems = (await send<PlanStart>('POST', `/plans/${id()}/approve`)).problems;
    });
  const startRun = () => write(async () => (startProblems = (await send<PlanStart>('POST', `/plans/${id()}/start`)).problems));
  const chooseRunType = (runType: string) =>
    write(async () => {
      if (edited) {
        await save();
      }

      await send('PUT', `/plans/${id()}/run-type`, { runType });
    });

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
    void openTask(tasks.length - 1);
  }

  /** Opens one task as a form and puts the keyboard in its title. */
  async function openTask(index: number) {
    editing = index;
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
    editing = null;
  }
</script>

<svelte:head><title>Plan {ticket.key} · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Plan <span class="mono">{ticket.key}</span></h1>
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

  {#if plan === null}
    <section class="panel form" aria-label="Write plan">
      <p>The agent researches the code first, then plans the tasks, each in a fresh session. It gets the spec and its rules, never the hidden scenarios, and finds the files to change in the code itself.</p>
      {#if problem}
        <p class="field-problem" role="alert">{problem}</p>
      {/if}
      <div class="actions">
        <button class="button primary" id="write" disabled={busy} onclick={() => writePlan(false)}>{busy ? 'Writing plan…' : 'Write plan'}</button>
      </div>
    </section>
  {:else}
    <section class="plan-section" aria-labelledby="review-heading">
      <div class="section-head">
        <h2 id="review-heading">Plan review</h2>
        {#if approved}
          <span class="state filled">Approved by {plan.approvedBy}</span>
        {/if}
      </div>
      <ol class="plan-checks panel" id="checks" aria-label="Five checks">
        {#each plan.checks as check (check.number)}
          <li>
            <span class="state" class:filled={check.met} class:bad={!check.met}>{check.number}. {check.label}</span>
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
      <p id="run-type">
        <strong>{runType?.description ?? plan.runType}</strong>
        <span class="detail"><span class="mono">{plan.runType}</span>{#if fromIssueType} · from {tracker} type {ticket.issueType}{/if}</span>
      </p>
      {#if !approved}
        <label for="run-type-choice">Another run type</label>
        <select id="run-type-choice" value={plan.runType} disabled={busy} onchange={(e) => chooseRunType(e.currentTarget.value)}>
          {#each view.runTypes as type (type.name)}
            <option value={type.name}>{type.description}</option>
          {/each}
        </select>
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
          <button class="button primary" id="start-run" disabled={busy} onclick={startRun}>Start run</button>
        </div>
      {/if}
    </section>

    <details class="panel scenarios">
      <summary>Research findings</summary>
      <p class="ticket-text">{plan.research}</p>
    </details>

    <section class="plan-section" aria-labelledby="tasks-heading">
      <div class="section-head">
        <h2 id="tasks-heading">Tasks</h2>
        <span class="tally">{tasks.length} {tasks.length === 1 ? 'task' : 'tasks'}</span>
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
                <span class="task-title" class:missing={task.title.trim() === ''}>{task.title.trim() || 'No title'}</span>
                <span class="task-meta">
                  <span class="size-label" class:bad={task.size === 'L'} title="{task.size}: {sizeText[task.size]}">{task.size}</span>
                  {#if risk}
                    <span class="task-risk tier-{risk.toLowerCase()}" title="The highest risk zone of its files (risk-zones.yaml)">
                      <span class="tier">{#if risk === 'High'}<Icon name="alert" />{/if}{risk} risk</span>
                    </span>
                  {/if}
                </span>
              {/if}
            </div>

            {#if editing === i}
              <div class="task-edit">
                <label for="task-check-{i}">Test or check</label>
                <input id="task-check-{i}" bind:value={task.check} />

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
            {:else}
              <dl class="task-facts">
                <dt>Check</dt>
                <dd class:missing={task.check.trim() === ''}>{task.check.trim() || 'No test or check'}</dd>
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
              </dl>
              {#if !approved}
                <div class="task-actions">
                  <button class="button quiet" id="edit-task-{i}" disabled={busy} onclick={() => openTask(i)} aria-label="Edit task {i + 1}">Edit</button>
                  <button class="button quiet" disabled={busy} onclick={() => removeTask(i)} aria-label="Remove task {i + 1}">Remove</button>
                  {#if task.size === 'L'}
                    <!-- Only an L task fails check 3, so only it needs the agent's split (REQ-034 AC6). -->
                    <button class="button quiet" disabled={busy || plan.tasks[i] === undefined} onclick={() => split(i)} aria-label="Split task {i + 1}">Split</button>
                  {/if}
                </div>
              {/if}
            {/if}
          </li>
        {/each}
      </ol>
      {#if !approved}
        <div class="actions">
          <button class="button quiet" id="add-task" disabled={busy} onclick={addTask}>Add task</button>
        </div>
      {/if}
    </section>

    <section class="panel form plan-notes" aria-labelledby="notes-heading">
      <div class="section-head">
        <h2 id="notes-heading">Risk and scope</h2>
        {#if !approved && !editingNotes}
          <button class="button quiet" id="edit-notes" disabled={busy} onclick={openNotes}>Edit</button>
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
        <div class="actions">
          <button class="button quiet" onclick={closeNotes}>Done</button>
        </div>
      {:else}
        <dl class="plan-notes-list">
          <dt>Risk</dt>
          <dd class:missing={risks.trim() === ''}>{risks.trim() || 'Not written'}</dd>
          <dt>Rollback</dt>
          <dd class:missing={rollback.trim() === ''}>{rollback.trim() || 'Not written'}</dd>
          <dt>Out of scope</dt>
          <dd class:missing={outOfScope.trim() === ''}>{outOfScope.trim() || 'Not written'}</dd>
          <dt>Open questions</dt>
          <dd>
            {#if lines(openQuestions).length === 0}
              None
            {:else}
              <ul class="open-list">
                {#each lines(openQuestions) as question, q (q)}
                  <li class="missing">{question}</li>
                {/each}
              </ul>
            {/if}
          </dd>
        </dl>
      {/if}
      {#if !approved && lines(openQuestions).length > 0}
        <p class="hint">Open questions go back to refinement: <a href="{base()}/refinement/{encodeURIComponent(ticket.key)}">answer them there</a>, then remove them here.</p>
      {/if}

      {#if problem}
        <p class="field-problem" role="alert">{problem}</p>
      {/if}

      {#if !approved}
        <div class="actions">
          <button class="button primary" id="approve" disabled={!passes || edited || busy} onclick={approve}>{busy ? 'Starting…' : 'Approve and start'}</button>
          <button class="button quiet" id="save" disabled={!edited || busy} onclick={saveDraft}>Save draft</button>
          <button class="button quiet" disabled={busy} onclick={() => writePlan(true)}>Write plan again</button>
        </div>
        {#if !passes}
          <p class="hint">One check red? No approve button: fix the plan until all five checks are met.</p>
        {/if}
      {/if}
    </section>
  {/if}
{/if}

