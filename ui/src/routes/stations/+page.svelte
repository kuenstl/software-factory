<script lang="ts">
  import { pageHref } from '#lib/routes.ts';
  import { base } from '#lib/paths.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const report = $derived(data.report);
</script>

<svelte:head><title>Station times · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Station times</h1>
    <span class="tally">{report.flows.length} finished {report.flows.length === 1 ? 'run' : 'runs'}</span>
  </div>
  <p class="lead">Where a ticket's time goes, from refinement to review: waiting and working per station, and the bottleneck.</p>
</header>

{#if report.flows.length === 0}
  <p class="panel empty-line">
    No finished runs yet. Station times appear once a run from an approved refinement has finished. <a href={pageHref('runs', base())}>Start runs</a>.
  </p>
{:else}
  <section aria-labelledby="stations-heading">
    <h2 id="stations-heading">Stations</h2>
    <div class="table-wrap">
      <table class="table stack" id="stations">
        <thead><tr><th>Station</th><th class="num">Runs</th><th class="num">Median wait</th><th class="num">Median work</th><th class="num">Median lead time</th></tr></thead>
        <tbody>
          {#each report.stations as station (station.station)}
            <tr data-station={station.station}>
              <td>
                {station.station}
                {#if station.station === report.bottleneck}
                  <span class="state bad">Bottleneck</span>
                {/if}
              </td>
              <td class="num" data-label="Runs">{station.runs}</td>
              <td class="num" data-label="Median wait">{station.medianWait}</td>
              <td class="num" data-label="Median work">{station.medianWork}</td>
              <td class="num" data-label="Median lead time">{station.medianLead}</td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
  </section>

  <section aria-labelledby="flows-heading">
    <h2 id="flows-heading">Runs</h2>
    <div class="table-wrap">
      <table class="table stack" id="flows">
        <thead>
          <tr>
            <th>Run</th><th>Ticket</th>
            {#each report.stationOrder as station (station)}
              <th class="num">{station}</th>
            {/each}
            <th class="num">Lead time</th>
          </tr>
        </thead>
        <tbody>
          {#each report.flows as flow (flow.runId)}
            <tr>
              <td class="key">{flow.runId}</td>
              <td class="key">{flow.ticketKey} <span class="detail">{flow.runType}</span></td>
              {#each report.stationOrder as station (station)}
                {@const span = flow.stations.find((s) => s.station === station)}
                <td class="num" data-label={station} title={span ? `wait ${span.wait}, work ${span.work}` : ''}>{span ? span.lead : '–'}</td>
              {/each}
              <td class="num" data-label="Lead time">{flow.lead}</td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
    <p class="detail">
      Planning is all waiting: from approval until someone plans the run. Implementation waits for the night window or a free slot, then the executor works.
      Verification covers the patch guard, verification and publishing. Review is the AI review; the time a person takes to decide is not recorded.
    </p>
  </section>
{/if}
