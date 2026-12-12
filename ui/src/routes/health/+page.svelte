<script lang="ts">
  import MilestoneNotice from '#lib/components/MilestoneNotice.svelte';
  import { desktopApp, offersSetupAgain } from '#lib/desktop.ts';
  import { clock, tally, ticketSyncText } from '#lib/format.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const health = $derived(data.health);
  // Jira or GitHub Issues (REQ-039 AC10).
  const tracker = $derived(health.issueTracker === 'GitHubIssues' ? 'GitHub Issues' : 'Jira');
  // Inside the desktop app the wiring is changed in the setup wizard (REQ-017 AC5.6).
  const app = desktopApp();
  const setupAgain = $derived(offersSetupAgain(health.mode, app));
</script>

<svelte:head><title>Health &amp; settings · Software Factory</title></svelte:head>

<header class="page-head">
  <h1>Health &amp; settings</h1>
  <p class="lead">How the factory is wired, and whether its configuration in <code>factory/</code> is valid.</p>
  {#if setupAgain}
    <p><button type="button" class="button" id="health-setup-again" onclick={() => app?.openSetup()}>Run setup again</button></p>
  {/if}
</header>
<MilestoneNotice feature="Connectivity checks and token expiry" milestone={9} requirement="REQ-008" />

<section aria-labelledby="wiring-heading">
  <h2 id="wiring-heading">Wiring</h2>
  <div class="table-wrap">
    <table class="table keyed" id="wiring">
      <tbody>
        <tr><th>Mode</th><td>{health.mode}</td></tr>
        <tr><th>{tracker}</th><td>{health.jira}</td></tr>
        {#if health.gitHubToken}
          <tr><th>GitHub token</th><td id="github-token">{health.gitHubToken}</td></tr>
        {/if}
        <tr><th>Source control</th><td>{health.sourceControl}</td></tr>
        <tr><th>Build server</th><td>{health.buildServer}</td></tr>
        <tr><th>Executors</th><td>{health.executors.join(', ')}</td></tr>
        <tr>
          <th>Tickets from {tracker}</th>
          <td id="ticket-sync">
            {#if health.ticketSync?.error}
              <span class="state bad">Not synced</span>
            {/if}
            {ticketSyncText(health.ticketSync)}
          </td>
        </tr>
      </tbody>
    </table>
  </div>
</section>

<section aria-labelledby="config-heading">
  <h2 id="config-heading">Factory configuration</h2>
  <div class="table-wrap">
    <table class="table keyed" id="factory-config">
      <tbody>
        <tr><th>Folder</th><td><code>{health.configDirectory}</code></td></tr>
        <tr><th>Commit</th><td><code>{health.configCommit ?? '—'}</code></td></tr>
        <tr>
          <th>Status</th>
          <td>
            {#if health.configValid}
              <span class="state filled">Valid</span>
            {:else}
              <span class="state bad">{tally(health.configProblems.length, 'problem', 'problems')}</span>
            {/if}
          </td>
        </tr>
        {#if health.configValid}
          <tr><th>Run types</th><td>{health.runTypes.join(', ')}</td></tr>
        {/if}
        {#if health.night}
          <tr>
            <th>Night</th>
            <td>{clock(health.night.start)}–{clock(health.night.end)}, at most {health.night.maxRunsPerNight} runs, {health.night.maxParallelRuns} in parallel</td>
          </tr>
        {/if}
      </tbody>
    </table>
  </div>
  {#if !health.configValid}
    <ul class="problems" id="config-problems">
      {#each health.configProblems as problem, i (i)}
        <li><code>{problem}</code></li>
      {/each}
    </ul>
  {/if}
</section>
