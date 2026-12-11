<script lang="ts">
  import { attempt, send } from '#lib/api.ts';
  import type { PlanRunsResponse, RunType, TicketRow } from '#lib/types.ts';

  // Report runs start with one button each (REQ-003 AC10): a tech-debt scan, a retrospective.
  // They change nothing and need no plan (REQ-024 AC4); a triage starts from its ticket's page.
  let { runTypes, tickets }: { runTypes: RunType[]; tickets: TicketRow[] } = $props();

  const LABELS: Readonly<Record<string, string>> = { 'tech-debt-scan': 'Scan tech debt', 'factory-retrospective': 'Run retrospective' };
  const buttons = $derived(runTypes.filter((t) => t.autonomy === 'report' && t.name !== 'triage'));

  let ticketKey = $state('');
  let busy = $state(false);
  let message = $state<string | null>(null);
  let problem = $state<string | null>(null);

  $effect.pre(() => {
    if (!tickets.some((t) => t.key === ticketKey) && tickets.length > 0) {
      ticketKey = tickets[0].key;
    }
  });

  async function start(runType: string) {
    busy = true;
    message = problem = null;
    let response: PlanRunsResponse | undefined;
    const refused = await attempt(async () => (response = await send<PlanRunsResponse>('POST', '/runs/report', { runType, ticketKey })));
    if (refused !== null || !response) {
      problem = refused;
    } else if (!response.accepted) {
      problem = response.problems.join(' ');
    } else {
      message = `Run ${response.runs[0].id} started. Its findings appear here when it ends.`;
    }

    busy = false;
  }
</script>

{#if buttons.length > 0}
  <section class="panel form" aria-labelledby="report-runs-heading" id="report-runs">
    <h2 id="report-runs-heading">Report runs</h2>
    <p class="hint">They read the code and report; they change nothing and need no plan.</p>
    <label for="report-ticket">Ticket</label>
    <select id="report-ticket" bind:value={ticketKey} disabled={busy}>
      {#each tickets as ticket (ticket.key)}
        <option value={ticket.key}>{ticket.key} {ticket.summary}</option>
      {/each}
    </select>
    {#if problem}
      <p class="field-problem" role="alert">{problem}</p>
    {/if}
    {#if message}
      <p class="hint" role="status">{message}</p>
    {/if}
    <div class="actions">
      {#each buttons as type (type.name)}
        <button class="button" id="report-{type.name}" disabled={busy || ticketKey === ''} title={type.description} onclick={() => start(type.name)}>{LABELS[type.name] ?? type.description}</button>
      {/each}
    </div>
  </section>
{/if}
