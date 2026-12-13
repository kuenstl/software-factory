<script lang="ts">
  import { onMount } from 'svelte';
  import { invalidateAll } from '$app/navigation';
  import { attempt, get, send } from '#lib/api.ts';
  import { desktopApp, offersSetupAgain } from '#lib/desktop.ts';
  import { clock, tally, ticketSyncText, utcMinute } from '#lib/format.ts';
  import { limit, minutes, shortCommit, showsTokens, tokenNeedsReplacing, tokenStateClass, tokenStateText } from '#lib/health.ts';
  import type { Connections, Token } from '#lib/types.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const health = $derived(data.health);
  const demo = $derived(health.mode === 'Demo');
  // Jira or GitHub Issues (REQ-039 AC10).
  const tracker = $derived(health.issueTracker === 'GitHubIssues' ? 'GitHub Issues' : 'Jira');
  // Inside the desktop app the systems are changed in the setup wizard (REQ-017 AC5.6).
  const app = desktopApp();
  const setupAgain = $derived(offersSetupAgain(health.mode, app));
  const tokens = $derived(health.tokens ?? []);
  const budgets = $derived(health.budgets ?? []);
  const withTokens = $derived(showsTokens(budgets));
  const commit = $derived(shortCommit(health.configCommit));
  const sync = $derived(ticketSyncText(health.ticketSync));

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

  // Replacing a token (REQ-008 AC5, ADR-sx4c): one form at a time; the value leaves the page with the request.
  let replacing = $state<string | null>(null);
  let value = $state('');
  let expiresOn = $state('');
  let saving = $state(false);
  let problem = $state<string | null>(null);
  let stored = $state<string | null>(null);

  function open(token: Token) {
    replacing = token.secret;
    value = '';
    expiresOn = '';
    problem = null;
    stored = null;
  }

  function close() {
    replacing = null;
    value = '';
    problem = null;
  }

  async function save(event: SubmitEvent) {
    event.preventDefault();
    const secret = replacing;
    if (secret === null) return;
    saving = true;
    problem = await attempt(() => send('PUT', `/health/tokens/${encodeURIComponent(secret)}`, { value, expiresOn: expiresOn || null }));
    saving = false;
    if (problem === null) {
      close();
      stored = secret;
      await invalidateAll();
      void check();
    }
  }
</script>

<svelte:head><title>Health &amp; settings · Software Factory</title></svelte:head>

<header class="page-head">
  <h1>Health &amp; settings</h1>
  <p class="lead">
    Whether the factory can work tonight: the systems it reaches, its tokens and its budgets.
  </p>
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
  <p class="note">
    <span id="ticket-sync">
      {#if health.ticketSync?.error}
        <span class="state bad">Not synced</span>
      {/if}
      Tickets from {tracker}: {sync}{sync.endsWith('.') ? '' : '.'}
    </span>
    {#if connections}
      <span id="connections-checked">Checked at {utcMinute(connections.checkedAt)} UTC; the checks only read.</span>
    {/if}
  </p>
</section>

{#if !demo}
  <section aria-labelledby="tokens-heading">
    <h2 id="tokens-heading">Tokens</h2>
    {#if tokens.length === 0}
      <p class="empty" id="no-tokens">The configured systems need no token.</p>
    {:else}
      <div class="table-wrap">
        <table class="table stack tokens" id="tokens">
          <thead><tr><th>System</th><th>Last valid day</th><th>State</th><th><span class="sr-only">Action</span></th></tr></thead>
          <tbody>
            {#each tokens as t (t.secret)}
              <tr data-secret={t.secret}>
                <td>
                  {t.for}
                  <span class="secret-name mono">{t.secret}</span>
                </td>
                <td data-label="Last valid day" class="mono">{t.expiresOn ?? '—'}</td>
                <td data-label="State"><span class="state {tokenStateClass(t)}">{tokenStateText(t)}</span></td>
                <td class="token-action">
                  {#if replacing !== t.secret}
                    <button
                      type="button"
                      class="button {tokenNeedsReplacing(t) ? 'primary' : 'quiet'}"
                      aria-label="{t.stored ? 'Replace' : 'Store'} the {t.for} token"
                      onclick={() => open(t)}>{t.stored ? 'Replace' : 'Store'}</button
                    >
                  {/if}
                </td>
              </tr>
              {#if replacing === t.secret}
                <tr class="token-form-row">
                  <td colspan="4">
                    <form class="token-form" id="token-form" onsubmit={save}>
                      <div class="token-field">
                        <label for="token-value">New {t.for} token</label>
                        <input id="token-value" type="password" autocomplete="off" spellcheck="false" required bind:value />
                      </div>
                      <div class="token-field date">
                        <label for="token-expires">Last valid day</label>
                        <input id="token-expires" type="date" bind:value={expiresOn} />
                      </div>
                      <div class="token-buttons">
                        <button type="submit" class="button primary" disabled={saving || value.trim() === ''}>{saving ? 'Saving…' : 'Save'}</button>
                        <button type="button" class="button quiet" onclick={close} disabled={saving}>Cancel</button>
                      </div>
                      <p class="hint">
                        The token is stored encrypted on the factory's machine and never shown again. With its last valid day the factory
                        warns 14 days before it expires.
                      </p>
                      {#if problem}
                        <p class="field-problem" role="alert">{problem}</p>
                      {/if}
                    </form>
                  </td>
                </tr>
              {/if}
            {/each}
          </tbody>
        </table>
      </div>
      {#if stored}
        <p class="note" id="token-stored" role="status">Stored the new {stored}.</p>
      {/if}
    {/if}
  </section>
{/if}

<section aria-labelledby="budgets-heading">
  <h2 id="budgets-heading">Night and budgets</h2>
  {#if health.night}
    <p id="night">
      Runs from {clock(health.night.start)} to {clock(health.night.end)}: at most {health.night.maxRunsPerNight} runs a night,
      {health.night.maxParallelRuns} at a time.
    </p>
  {/if}
  {#if budgets.length > 0}
    <div class="table-wrap">
      <table class="table stack" id="budgets" aria-labelledby="budgets-heading">
        <thead>
          <tr>
            <th>Run type</th>
            <th class="num">AI Credits</th>
            {#if withTokens}<th class="num">Tokens</th>{/if}
            <th class="num">Timeout</th>
          </tr>
        </thead>
        <tbody>
          {#each budgets as b (b.runType)}
            <tr data-run-type={b.runType}>
              <td>{b.runType === 'default' ? 'Default' : b.runType}</td>
              <td data-label="AI Credits" class="mono num">{limit(b.maxAiCredits)}</td>
              {#if withTokens}<td data-label="Tokens" class="mono num">{limit(b.maxTokens)}</td>{/if}
              <td data-label="Timeout" class="mono num">{minutes(b.timeoutMinutes)}</td>
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
    <p class="note" id="budgets-note">
      A run stops when it reaches its budget. GitHub bills Copilot in AI Credits, 1 AIC is USD 0.01.{withTokens
        ? ' Claude runs are limited by tokens.'
        : ''}
    </p>
  {/if}
</section>

<section aria-labelledby="config-heading">
  <h2 id="config-heading">Factory configuration</h2>
  <p id="factory-config">
    {#if health.configValid}
      <span class="state filled">Valid</span>
    {:else}
      <span class="state bad">{tally(health.configProblems.length, 'problem', 'problems')}</span>
    {/if}
    {#if commit}<span class="muted">· commit <code title={health.configCommit}>{commit}</code></span>{/if}
  </p>
  {#if !health.configValid}
    <p class="note">In <code>{health.configDirectory}</code>:</p>
    <ul class="problems" id="config-problems">
      {#each health.configProblems as p, i (i)}
        <li><code>{p}</code></li>
      {/each}
    </ul>
  {/if}
</section>

<style>
  .secret-name {
    display: block;
    font-size: var(--text-xs);
    color: var(--muted);
  }

  .token-action {
    text-align: right;
    white-space: nowrap;
  }

  .token-form-row td {
    background: var(--surface-hover);
  }

  .token-form {
    display: flex;
    flex-wrap: wrap;
    align-items: flex-end;
    gap: 0.75rem 1rem;
  }

  .token-field {
    display: flex;
    flex-direction: column;
    gap: 0.25rem;
    flex: 1 1 18rem;
  }

  .token-field.date {
    flex: 0 0 11rem;
  }

  .token-buttons {
    display: flex;
    gap: 0.5rem;
  }

  .token-form .hint,
  .token-form .field-problem {
    flex: 1 0 100%;
    margin: 0;
  }

  .token-form .hint {
    font-size: var(--text-sm);
  }

  /* Stacked on narrow screens: the form takes the whole row, and the action sits under the state. */
  @media (max-width: 860px) {
    .tokens .token-form-row {
      grid-template-columns: minmax(0, 1fr);
    }

    .tokens .token-form-row td {
      grid-row: auto;
      padding: 0.75rem 0 0;
      background: none;
    }

    .token-action {
      text-align: left;
    }
  }
</style>
