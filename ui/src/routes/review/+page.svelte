<script lang="ts">
  import { invalidateAll } from '$app/navigation';
  import { tick } from 'svelte';
  import { attempt, send } from '#lib/api.ts';
  import CodeBlock from '#lib/components/CodeBlock.svelte';
  import DiffView from '#lib/components/DiffView.svelte';
  import { fileList, parseHunk, step } from '#lib/diff.ts';
  import { plural, tierText } from '#lib/format.ts';
  import { base } from '#lib/paths.ts';
  import { hunkTop, nextOpen, UNPLACED, type Cursor, type Spot } from '#lib/review-nav.ts';
  import { browserStore, loadLayout, loadMarks, saveLayout, saveMarks, type Layout } from '#lib/review-marks.ts';
  import type { Finding } from '#lib/types.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  const board = $derived(data.board);

  let busy = $state(false);
  let problem = $state<string | null>(null);

  /** Runs a write and reloads the board either way, as the Blazor page did; a refusal stays on screen. */
  async function write(action: () => Promise<unknown>) {
    busy = true;
    problem = null;
    const refused = await attempt(action);
    await invalidateAll();
    problem = refused;
    busy = false;
  }

  const decide = (finding: Finding, accept: boolean) => write(() => send('POST', `/review/findings/${finding.id}/decision`, { accept }));
  const post = (pullRequest: number) => write(() => send('POST', `/review/pull-requests/${pullRequest}/post`));
  const review = (pullRequest: number) => write(() => send('POST', `/review/pull-requests/${pullRequest}/review`));

  // ---- Kept in the browser (REQ-026 AC2, AC6) ----

  const store = browserStore();
  let layout = $state<Layout>(loadLayout(store));
  /** Reviewed hunk indexes per pull request, for the review currently shown. */
  let marks = $state<Record<number, Set<number>>>({});

  $effect(() => {
    const loaded: Record<number, Set<number>> = {};
    for (const entry of board) {
      if (entry.review) loaded[entry.pullRequestId] = loadMarks(store, entry.pullRequestId, entry.review.reviewedAt);
    }
    marks = loaded;
  });

  function setLayout(next: Layout) {
    layout = next;
    saveLayout(store, next);
  }

  function toggleReviewed(pullRequest: number, index: number) {
    const entry = board.find((e) => e.pullRequestId === pullRequest);
    if (!entry?.review) return;
    const next = new Set(marks[pullRequest] ?? []);
    if (!next.delete(index)) next.add(index);
    marks = { ...marks, [pullRequest]: next };
    saveMarks(store, pullRequest, entry.review.reviewedAt, next);
  }

  const isReviewed = (pullRequest: number, index: number) => marks[pullRequest]?.has(index) ?? false;

  // ---- Keyboard (REQ-026 AC5) ----

  const hunkId = (pullRequest: number, index: number) => `pr-${pullRequest}-hunk-${index}`;

  /** Every hunk on the board in page order. */
  const allHunks = $derived(board.flatMap((e) => (e.review?.hunks ?? []).map((_, index) => ({ pullRequest: e.pullRequestId, index }))));

  /**
   * The findings the keyboard can reach, in page order: those of hunks on screen. A hunk marked
   * reviewed is folded, so its findings are skipped until it is unfolded.
   */
  const visible = $derived(
    board.flatMap((e) =>
      (e.review?.hunks ?? []).flatMap((hunk, index) => {
        if (isReviewed(e.pullRequestId, index)) return [];
        const position = allHunks.findIndex((h) => h.pullRequest === e.pullRequestId && h.index === index);
        const shown = new Set(parseHunk(hunk.diff).lines.map((l) => l.newLine));
        return e.findings
          .filter((f) => f.hunkIndex === index)
          .map((f) => ({
            finding: f,
            // A finding whose line is not in the diff is drawn above the lines, so it comes first (REQ-026 AC3).
            spot: { id: f.id, hunk: position, line: shown.has(f.line) ? f.line : UNPLACED, open: f.status === 'Open' }
          }));
      })
    )
  );

  let currentHunk = $state<number | null>(null);
  /** Where the keyboard stands: a finding, or the top of a hunk. Kept after its finding is decided. */
  let cursor = $state<Cursor | null>(null);
  const currentFinding = $derived(cursor === null || cursor.id < 0 ? null : cursor.id);

  // After a reload the board can have fewer hunks ("Review again", a pull request posted and gone).
  $effect(() => {
    if (currentHunk !== null && currentHunk >= allHunks.length) {
      currentHunk = null;
      cursor = null;
    }
  });

  async function goToHunk(position: number | null) {
    currentHunk = position;
    if (position === null) return;
    const { pullRequest, index } = allHunks[position];
    if (cursor === null || cursor.hunk !== position) cursor = hunkTop(position);
    await tick();
    const element = document.getElementById(hunkId(pullRequest, index));
    element?.focus({ preventScroll: true });
    element?.scrollIntoView({ block: 'start', behavior: 'smooth' });
  }

  async function goToFinding(spot: Spot | null) {
    if (spot === null) return;
    cursor = spot;
    currentHunk = spot.hunk;
    await tick();
    document.getElementById(`finding-${spot.id}`)?.scrollIntoView({ block: 'center', behavior: 'smooth' });
  }

  /** The finding `a` and `d` act on: the current one while it is on screen and open, else the first open one of the current hunk. */
  function targetFinding(): { finding: Finding; spot: Spot } | undefined {
    const current = visible.find((v) => v.finding.id === currentFinding && v.spot.open);
    return current ?? visible.find((v) => v.spot.hunk === currentHunk && v.spot.open);
  }

  /** Decides the target finding, then moves on to the next open finding (REQ-026 AC5). */
  function decideByKey(accept: boolean) {
    const target = targetFinding();
    if (!target || busy) return;
    const next = nextOpen(visible.map((v) => v.spot), target.spot);
    void decide(target.finding, accept);
    if (next) void goToFinding(next);
    else cursor = target.spot;
  }

  function onkeydown(event: KeyboardEvent) {
    if (event.ctrlKey || event.metaKey || event.altKey || event.defaultPrevented) return;
    const target = event.target as HTMLElement | null;
    if (target?.closest('input, textarea, select, [contenteditable="true"]')) return;

    switch (event.key) {
      case 'j':
        void goToHunk(step(currentHunk, allHunks.length, 1));
        break;
      case 'k':
        void goToHunk(step(currentHunk, allHunks.length, -1));
        break;
      case 'n':
        void goToFinding(nextOpen(visible.map((v) => v.spot), cursor));
        break;
      case 'a':
      case 'd':
        decideByKey(event.key === 'a');
        break;
      case 'r':
        if (currentHunk !== null && allHunks[currentHunk]) toggleReviewed(allHunks[currentHunk].pullRequest, allHunks[currentHunk].index);
        break;
      case 'u':
        setLayout(layout === 'unified' ? 'split' : 'unified');
        break;
      default:
        return;
    }
    event.preventDefault();
  }

  const isCurrent = (pullRequest: number, index: number) =>
    currentHunk !== null && allHunks[currentHunk]?.pullRequest === pullRequest && allHunks[currentHunk]?.index === index;
</script>

<svelte:head><title>Review · Software Factory</title></svelte:head>
<svelte:window {onkeydown} />

<header class="page-head">
  <div class="page-title">
    <h1>Review</h1>
    <span class="tally">{plural(board.length, 'open pull request')}</span>
  </div>
  <p class="lead">Factory pull requests split into hunks, highest risk first. Two independent reviewer passes; only findings both agree on are shown. Nothing reaches Bitbucket until you post it, and nothing is ever merged here.</p>
</header>

{#if problem}
  <p class="field-problem" role="alert">{problem}</p>
{/if}

{#if board.length === 0}
  <p class="panel empty-line">No open factory pull request. Successful night runs open them; see the <a href="{base()}/morning-report">morning report</a>.</p>
{:else}
  <div class="review-tools">
    <div class="segmented" role="group" aria-label="Diff layout">
      <button class="button quiet" class:chosen={layout === 'unified'} aria-pressed={layout === 'unified'} onclick={() => setLayout('unified')}>Unified</button>
      <button class="button quiet" class:chosen={layout === 'split'} aria-pressed={layout === 'split'} onclick={() => setLayout('split')}>Side by side</button>
    </div>
    <details class="shortcuts">
      <summary>Keyboard shortcuts</summary>
      <dl>
        <dt><kbd>j</kbd> <kbd>k</kbd></dt><dd>Next and previous hunk</dd>
        <dt><kbd>n</kbd></dt><dd>Next open finding</dd>
        <dt><kbd>a</kbd> <kbd>d</kbd></dt><dd>Accept or dismiss the current finding and go to the next</dd>
        <dt><kbd>r</kbd></dt><dd>Mark the current hunk reviewed</dd>
        <dt><kbd>u</kbd></dt><dd>Unified or side by side</dd>
      </dl>
    </details>
  </div>
{/if}

{#each board as entry (entry.pullRequestId)}
  {@const id = entry.pullRequestId}
  {@const accepted = entry.findings.filter((f) => f.status === 'Accepted').length}
  <section class="review" id="pr-{id}" aria-labelledby="pr-{id}-title">
    <div class="section-head">
      <h2 id="pr-{id}-title"><span class="mono">#{id}</span> {entry.title}</h2>
    </div>
    <p class="review-meta">
      <span class="mono">{entry.fromBranch}</span> → <span class="mono">{entry.toBranch}</span>
      {#if entry.review}
        <span>· {plural(entry.findings.length, 'finding')} kept, {entry.review.droppedFindings} dropped (only one pass)</span>
        <span>· {marks[id]?.size ?? 0} of {plural(entry.review.hunks.length, 'hunk')} reviewed</span>
      {/if}
    </p>
    <div class="actions">
      <button class="button primary" id="post-{id}" disabled={accepted === 0 || busy} onclick={() => post(id)}>Post {plural(accepted, 'accepted finding')} to Bitbucket</button>
      <button class="button quiet" disabled={busy} onclick={() => review(id)}>{entry.review ? 'Review again' : 'Review'}</button>
    </div>

    {#if entry.review}
      {@const hunks = entry.review.hunks}
      <div class="review-body">
        <nav class="panel files" aria-label="Files of pull request #{id}">
          <ul>
            {#each fileList(hunks, entry.findings) as file (file.path)}
              <li>
                <a href="#{hunkId(id, file.firstHunk)}" class="tier-{file.tier.toLowerCase()}" onclick={(e) => { e.preventDefault(); void goToHunk(allHunks.findIndex((h) => h.pullRequest === id && h.index === file.firstHunk)); }}>
                  <span class="tier">{file.tier}</span>
                  <span class="mono path">{file.path}</span>
                  <span class="count" class:zero={file.openFindings === 0} title="Open findings">{file.openFindings}</span>
                </a>
              </li>
            {/each}
          </ul>
        </nav>

        <ol class="hunks">
          {#each hunks as hunk, index (index)}
            {@const findings = entry.findings.filter((f) => f.hunkIndex === index)}
            {@const reviewed = isReviewed(id, index)}
            <li class="panel hunk tier-{hunk.tier.toLowerCase()}" class:current={isCurrent(id, index)} class:reviewed id={hunkId(id, index)} tabindex="-1">
              <div class="hunk-head">
                <span class="tier">{hunk.tier}</span>
                <span class="mono path">{hunk.filePath}</span>
                {#if hunk.contextName.length > 0}
                  <span class="mono member">{hunk.contextName}</span>
                {/if}
                <button class="button quiet mark-reviewed" class:chosen={reviewed} aria-pressed={reviewed} onclick={() => toggleReviewed(id, index)}>
                  {reviewed ? 'Reviewed' : 'Mark reviewed'}
                </button>
              </div>
              {#if !reviewed}
                <p class="hunk-why">
                  {tierText(hunk)}
                  {#each [...hunk.signals, ...hunk.categories] as signal, i (i)}
                    <span class="signal">{signal}</span>
                  {/each}
                </p>

                <DiffView path={hunk.filePath} diff={hunk.diff} {findings} {layout} {busy} {currentFinding} ondecide={decide} />

                <details class="hunk-code">
                  <summary>Context and spec section</summary>
                  <h3>{hunk.contextName.length > 0 ? `Context: ${hunk.contextName}` : 'Context'}</h3>
                  <CodeBlock path={hunk.filePath} text={hunk.context} numbered />
                  <h3>Spec section given to the reviewer</h3>
                  <CodeBlock path="spec.md" text={hunk.specSection} />
                </details>
              {/if}
            </li>
          {/each}
        </ol>
      </div>

      {@const orphans = entry.findings.filter((f) => f.hunkIndex < 0 || f.hunkIndex >= hunks.length)}
      {#if orphans.length > 0}
        <div class="panel hunk" id="pr-{id}-orphans">
          <div class="hunk-head"><span class="tier">Earlier findings</span></div>
          <p class="hunk-why">Decided before the last review; their file is no longer in the diff.</p>
          <ul class="findings">
            {#each orphans as finding (finding.id)}
              <li class="finding-row">
                <span class="severity sev-{finding.severity.toLowerCase()}">{finding.severity}</span>
                <span class="reason"><span class="mono">{finding.filePath} line {finding.line}</span> {finding.reason}</span>
                <span class="decision"><span class="state" class:filled={finding.status !== 'Dismissed'}>{finding.status}</span></span>
              </li>
            {/each}
          </ul>
        </div>
      {/if}
    {/if}
  </section>
{/each}
