<script lang="ts">
  import { onMount } from 'svelte';
  import { get } from '#lib/api.ts';
  import { desktopApp, offersSetupAgain } from '#lib/desktop.ts';
  import { clock, tally, ticketSyncText, utcMinute } from '#lib/format.ts';
  import { limit, minutes, tokenStateClass, tokenStateText, tokensNeedAction } from '#lib/health.ts';
  import type { Connections } from '#lib/types.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const health = $derived(data.health);
  // Jira or GitHub Issues (REQ-039 AC10).
  const tracker = $derived(health.issueTracker === 'GitHubIssues' ? 'GitHub Issues' : 'Jira');
  // Inside the desktop app the wiring is changed in the setup wizard (REQ-017 AC5.6).
  const app = desktopApp();
  const setupAgain = $derived(offersSetupAgain(health.mode, app));
  const tokens = $derived(health.tokens ?? []);
  const budgets = $derived(health.budgets ?? []);

  // The checks call the real systems, so they run after the page is shown, and again on request (REQ-008 AC1).
  let connections = $state<Connections | null>(null);
  let checking = $state(false);
  let checkError = $state<string | null>(null);
  const failed = $derived(connections?.checks.filter((c) => !c.reachable).length ?? 0);

  async function check() {
    checking = true;
    checkError = null;
    try {
      connections = await get<Connections>('/health/connections');
    } catch (e) {
      checkError = e instanceof Error ? e.message : String(e);
    } finally {
      checking = false;
    }
  }

  onMount(check);
</script>

<svelte:head><title>Health &amp; settings · Software Factory</title></svelte:head>

<header class="page-head">
  <h1>Health &amp; settings</h1>
  <p class="lead">How the factory is wired, and whether its configuration in <code>factory/</code> is valid.</p>
  {#if setupAgain}
    <p><button type="button" class="button" id="health-setup-again" onclick={() => app?.openSetup()}>Run setup again</button></p>
  {/if}
</header>

<section aria-labelledby="connections-heading">
  <div class="section-head">
    <h2 id="connections-heading">
      Connections
      {#if connections && !checking}
        <span class="tally">{failed === 0 ? 'All reachable' : `${failed} failed`}</span>
      {/if}
    </h2>
    <button type="button" class="button" id="check-connections" onclick={check} disabled={checking}>
      {checking ? 'Checking…' : 'Check again'}
    </button>
  </div>
  <div class="table-wrap">
    <table class="table stack" id="connections" aria-busy={checking}>
      <thead><tr><th>System</th><th>State</th><th>What it answered</th><th>Took</th></tr></thead>
      <tbody>
        {#if connections}
          {#each connections.checks as c (c.system)}
            <tr data-system={c.system}>
              <td>{c.system}</td>
              <td data-label="State"><span class="state {c.reachable ? 'filled' : 'bad'}">{c.reachable ? 'Reachable' : 'Failed'}</span></td>
              <td data-label="Answer">{c.detail}</td>
              <td data-label="Took" class="mono">{c.milliseconds} ms</td>
            </tr>
          {/each}
        {:else}
          <tr><td colspan="4"><span class="state">{checkError ? `Could not run the checks: ${checkError}` : 'Checking…'}</span></td></tr>
        {/if}
      </tbody>
    </table>
  </div>
  {#if connections}
    <p class="note" id="connections-checked">Checked at {utcMinute(connections.checkedAt)} UTC. The checks only read.</p>
  {/if}
</section>

<section aria-labelledby="tokens-heading">
  <h2 id="tokens-heading">Tokens</h2>
  {#if tokens.length === 0}
    <p class="empty" id="no-tokens">{health.mode === 'Demo' ? 'Demo mode uses no tokens.' : 'The configured systems need no token.'}</p>
  {:else}
    <div class="table-wrap">
      <table class="table stack" id="tokens">
        <thead><tr><th>Secret</th><th>For</th><th>Expires</th><th>State</th></tr></thead>
        <tbody>
          {#each tokens as t (t.secret)}
            <tr data-secret={t.secret}>
              <td><code>{t.secret}</code></td>
              <td data-label="For">{t.for}</td>
              <td data-label="Expires" class="mono">{t.expiresOn ?? '—'}</td>
              <td data-label="State"><span class="state {tokenStateClass(t)}">{tokenStateText(t)}</span></td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
    {#if tokensNeedAction(tokens)}
      <p class="note" id="tokens-help">
        Store a token with its last valid day, <code>Factory.Web secrets set jira-token 2027-03-01</code> (the token on standard input), or
        record the date of a stored one with <code>Factory.Web secrets expires jira-token 2027-03-01</code>. The factory warns 14 days before.
      </p>
    {/if}
  {/if}
</section>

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
  {#if budgets.length > 0}
    <h3 id="budgets-heading">Run budgets</h3>
    <div class="table-wrap">
      <table class="table stack" id="budgets" aria-labelledby="budgets-heading">
        <thead><tr><th>Run type</th><th>Tokens</th><th>Premium requests</th><th>Timeout</th></tr></thead>
        <tbody>
          {#each budgets as b (b.runType)}
            <tr data-run-type={b.runType}>
              <td>{b.runType === 'default' ? 'Default' : b.runType}</td>
              <td data-label="Tokens" class="mono">{limit(b.maxTokens)}</td>
              <td data-label="Premium requests" class="mono">{limit(b.maxPremiumRequests)}</td>
              <td data-label="Timeout" class="mono">{minutes(b.timeoutMinutes)}</td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
  {/if}
  {#if !health.configValid}
    <ul class="problems" id="config-problems">
      {#each health.configProblems as problem, i (i)}
        <li><code>{problem}</code></li>
      {/each}
    </ul>
  {/if}
</section>
