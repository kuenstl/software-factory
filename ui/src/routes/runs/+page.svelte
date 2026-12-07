<script lang="ts">
  import { invalidateAll } from '$app/navigation';
  import { attempt, send } from '#lib/api.ts';
  import { clock, nightName, plural, runStateClass, thousands } from '#lib/format.ts';
  import { base } from '#lib/paths.ts';
  import type { PlanRunsResponse } from '#lib/types.ts';
  import { untrack } from 'svelte';
  import { SvelteSet } from 'svelte/reactivity';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const planner = $derived(data.planner);

  const tickets = new SvelteSet<string>();
  const versions = new SvelteSet<string>();
  let runTypeName = $state('');
  let executor = $state('');
  let startNow = $state(false);
  let busy = $state(false);
  let problems = $state<string[]>([]);

  const runType = $derived(planner.runTypes.find((t) => t.name === runTypeName));
  const count = $derived(tickets.size * versions.size);

  // The first run type and executor until the person picks others; they stay picked across reloads.
  $effect.pre(() => {
    if (!planner.runTypes.some((t) => t.name === runTypeName) && planner.runTypes.length > 0) {
      const first = planner.runTypes[0].name;
      untrack(() => pickRunType(first));
    }

    if (!planner.executors.includes(executor) && planner.executors.length > 0) {
      executor = planner.executors[0];
    }
  });

  /** A run type starts with its default prompt version. */
  function pickRunType(name: string) {
    runTypeName = name;
    versions.clear();
    const chosen = planner.runTypes.find((t) => t.name === runTypeName);
    if (chosen) {
      versions.add(chosen.defaultPromptVersion);
    }
  }

  function toggle(set: SvelteSet<string>, value: string, on: boolean) {
    if (on) {
      set.add(value);
    } else {
      set.delete(value);
    }
  }

  async function plan(event: SubmitEvent) {
    event.preventDefault();
    busy = true;
    problems = [];
    let response: PlanRunsResponse | undefined;
    const request = { ticketKeys: [...tickets].sort(), runType: runTypeName, promptVersions: [...versions].sort(), executor, startNow };
    const refused = await attempt(async () => (response = await send<PlanRunsResponse>('POST', '/runs', request)));
    if (refused !== null || !response) {
      problems = refused === null ? [] : [refused];
    } else {
      problems = response.problems;
      if (response.accepted) {
        tickets.clear();
      }

      await invalidateAll();
    }

    busy = false;
  }
</script>

<svelte:head><title>Plan runs · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Plan runs</h1>
    <span class="tally" id="budget">{planner.budget.runs} of {planner.budget.maxRuns} runs tonight · {thousands(planner.budget.tokens)} tokens</span>
  </div>
  <p class="lead">Pick approved specs, a run type and one or more prompt versions. Two versions of one ticket become an A/B pair in the morning report.</p>
</header>

<section aria-labelledby="plan-heading">
  <h2 id="plan-heading">New runs</h2>
  <form class="panel form" onsubmit={plan}>
    <fieldset>
      <legend>Approved specs</legend>
      {#if planner.approvedTickets.length === 0}
        <p class="empty-line">No approved spec yet. <a href="{base()}/refinement">Refine a ticket</a> first.</p>
      {/if}
      {#each planner.approvedTickets as ticket (ticket.key)}
        <label class="choice">
          <input type="checkbox" checked={tickets.has(ticket.key)} onchange={(e) => toggle(tickets, ticket.key, e.currentTarget.checked)} />
          <span class="mono">{ticket.key}</span> {ticket.summary}
        </label>
      {/each}
    </fieldset>

    <label for="run-type">Run type</label>
    <select id="run-type" value={runTypeName} onchange={(e) => pickRunType(e.currentTarget.value)}>
      {#each planner.runTypes as type (type.name)}
        <option value={type.name}>{type.name}: {type.description}</option>
      {/each}
    </select>

    <fieldset>
      <legend>Prompt versions</legend>
      {#each runType?.promptVersions ?? [] as version (version)}
        <label class="choice">
          <input type="checkbox" checked={versions.has(version)} onchange={(e) => toggle(versions, version, e.currentTarget.checked)} />
          <span class="mono">{version}</span>
        </label>
      {/each}
    </fieldset>

    <label for="executor">Executor</label>
    <select id="executor" bind:value={executor}>
      {#each planner.executors as name (name)}
        <option value={name}>{name}</option>
      {/each}
    </select>

    <fieldset>
      <legend>When</legend>
      <label class="choice"><input type="radio" name="when" value={false} bind:group={startNow} /> Tonight, {clock(planner.windowStart)} to {clock(planner.windowEnd)}</label>
      <label class="choice"><input type="radio" name="when" value={true} bind:group={startNow} /> Start now (within 30 seconds)</label>
    </fieldset>

    {#if problems.length > 0}
      <ul class="problems" role="alert">
        {#each problems as problem, i (i)}
          <li>{problem}</li>
        {/each}
      </ul>
    {/if}

    <div class="actions">
      <button class="button primary" type="submit" id="plan" disabled={count === 0 || busy}>Plan {plural(count, 'run')}</button>
    </div>
  </form>
</section>

<section aria-labelledby="planned-heading">
  <div class="section-head">
    <h2 id="planned-heading">Runs of the night of {nightName(planner.night)}</h2>
    <a class="button quiet" href="{base()}/morning-report/{planner.night}">Morning report</a>
  </div>
  {#if planner.runs.length === 0}
    <p class="panel empty-line">Nothing planned for this night yet.</p>
  {:else}
    <div class="table-wrap">
      <table class="table stack" id="runs">
        <thead><tr><th>Run</th><th>Ticket</th><th>Run type</th><th>Version</th><th>Executor</th><th>Starts</th><th>State</th></tr></thead>
        <tbody>
          {#each planner.runs as run (run.id)}
            <tr>
              <td class="key">{run.id}</td>
              <td class="key">{run.ticketKey}</td>
              <td>{run.runType}</td>
              <td class="mono">{run.promptVersion}{run.abTest ? ' (A/B)' : ''}</td>
              <td data-label="Executor">{run.executor}</td>
              <td class="when" data-label="Starts">{run.startsNow ? 'now' : 'in the window'}</td>
              <td><span class="state {runStateClass(run.status)}">{run.status}</span></td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
  {/if}
</section>
