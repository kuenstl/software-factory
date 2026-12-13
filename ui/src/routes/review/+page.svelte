<script lang="ts">
  import { invalidateAll } from '$app/navigation';
  import { page } from '$app/state';
  import { tick } from 'svelte';
  import { attempt, get, send } from '#lib/api.ts';
  import CodeBlock from '#lib/components/CodeBlock.svelte';
  import DiffView from '#lib/components/DiffView.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import { fileList, parseHunk, step, type FileEntry } from '#lib/diff.ts';
  import { plural, tierText } from '#lib/format.ts';
  import { base } from '#lib/paths.ts';
  import { pageHref } from '#lib/routes.ts';
  import { hunkTop, nextOpen, UNPLACED, type Cursor, type Spot } from '#lib/review-nav.ts';
  import { byConfidence } from '#lib/review-confidence.ts';
  import { compareRuns, foldableRepeats, groupByTicket, repeats, reviewTree, splitPath, type TicketGroup } from '#lib/review-groups.ts';
  import { browserStore, loadLayout, loadMarks, saveLayout, saveMarks, type Layout } from '#lib/review-marks.ts';
  import { chosenPullRequest, pullRequestHref } from '#lib/review-select.ts';
  import { fixOffer } from '#lib/review-fix.ts';
  import { mainCheckText, type MainCheckText } from '#lib/main-check.ts';
  import { noteLabel, noteParts, notesFor } from '#lib/review-notes.ts';
  import type { BoardEntry, Finding, MainCheck } from '#lib/types.ts';
  import type { PageData } from './$types';

  let { data }: { data: PageData } = $props();
  /** Open low-confidence findings stay hidden until asked for (REQ-007 AC14). */
  let showLow = $state(false);
  const shown = $derived(byConfidence(data.board, showLow));
  /** The board in list order: the runs of one ticket together (REQ-026 AC10). */
  const groups = $derived(groupByTicket(shown.board));
  const board = $derived(groups.flatMap((g) => g.entries));

  // ---- One pull request at a time (REQ-026 AC14, ADR-0047) ----

  const chosenId = $derived(chosenPullRequest(board, page.url));
  const entry = $derived(board.find((e) => e.pullRequestId === chosenId) ?? null);
  const group = $derived(groups.find((g) => g.entries.some((e) => e.pullRequestId === chosenId)) ?? null);
  const href = (pullRequest: number) => pullRequestHref(pageHref('review', base()), pullRequest);

  /** The pull request list's own scroll pane: the chosen row is kept in it, the window does not move (REQ-026 AC14). */
  let prList = $state<HTMLElement | null>(null);
  $effect(() => {
    if (chosenId === null || prList === null) return;
    const row = prList.querySelector<HTMLElement>('[aria-current="page"]');
    if (!row) return;
    const list = prList.getBoundingClientRect();
    const box = row.getBoundingClientRect();
    // The list's heading stays on top of the pane, so the rows' space starts below it.
    const top = list.top + (prList.querySelector<HTMLElement>('.rail-head')?.offsetHeight ?? 0);
    if (box.top < top) prList.scrollTop += box.top - top;
    else if (box.bottom > list.bottom) prList.scrollTop += box.bottom - list.bottom;
  });

  let busy = $state(false);
  let problem = $state<string | null>(null);

  /** Runs a write and reloads the board either way; a refusal stays on screen. */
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
  const runReview = (pullRequest: number) => write(() => send('POST', `/review/pull-requests/${pullRequest}/review`));
  /** A review fix run for the accepted findings (REQ-nj7d AC2). */
  const fix = (pullRequest: number) => write(() => send('POST', `/review/pull-requests/${pullRequest}/fix`));

  // ---- Against the current main (REQ-s7r2 AC1): checked when a pull request is chosen ----

  let main = $state<{ pullRequest: number; text: MainCheckText | null } | null>(null);
  $effect(() => {
    const pullRequest = chosenId;
    if (pullRequest === null) return;
    main = { pullRequest, text: null };
    get<MainCheck>(`/review/pull-requests/${pullRequest}/main`).then(
      (check) => {
        if (main?.pullRequest === pullRequest) main = { pullRequest, text: mainCheckText(check) };
      },
      (error: unknown) => {
        if (main?.pullRequest === pullRequest)
          main = { pullRequest, text: { text: `Not checked against main: ${error instanceof Error ? error.message : 'the check failed'}.`, attention: true, conflicts: [] } };
      }
    );
  });

  // ---- Kept in the browser (REQ-026 AC2, AC6) ----

  const store = browserStore();
  let layout = $state<Layout>(loadLayout(store));
  /** Files marked viewed per pull request, for the review currently shown. */
  let marks = $state<Record<number, Set<string>>>({});

  $effect(() => {
    const loaded: Record<number, Set<string>> = {};
    for (const e of board) {
      if (e.review) loaded[e.pullRequestId] = loadMarks(store, e.pullRequestId, e.review.reviewedAt);
    }
    marks = loaded;
  });

  function setLayout(next: Layout) {
    layout = next;
    saveLayout(store, next);
  }

  function toggleViewed(pullRequest: number, path: string) {
    const e = board.find((b) => b.pullRequestId === pullRequest);
    if (!e?.review) return;
    const next = new Set(marks[pullRequest] ?? []);
    if (!next.delete(path)) next.add(path);
    marks = { ...marks, [pullRequest]: next };
    saveMarks(store, pullRequest, e.review.reviewedAt, next);
  }

  const isViewed = (pullRequest: number, path: string) => marks[pullRequest]?.has(path) ?? false;

  /** The files of a pull request's review, in the order of each file's riskiest hunk (REQ-026 AC4). */
  const filesOf = (e: BoardEntry): FileEntry[] => (e.review ? fileList(e.review.hunks, e.findings) : []);
  /** Viewed files that are still in the review: marks of files gone from the diff do not count. */
  const viewedCount = (e: BoardEntry) => filesOf(e).filter((f) => isViewed(e.pullRequestId, f.path)).length;

  /** The shown pull request's files by folder, files with findings first and tests last (REQ-026 AC4, ADR-28zk, ADR-pr4m): the tree on the left and the hunks follow this order. */
  /** Files with a finding, open or decided: a decision never moves a file (ADR-pr4m). */
  const withFindings = $derived(new Set(entry?.findings.map((f) => entry.review?.hunks[f.hunkIndex]?.filePath ?? '') ?? []));
  const tree = $derived(entry ? reviewTree(filesOf(entry), withFindings) : []);
  const files = $derived(tree.flatMap((g) => g.files));
  const positionOf = $derived(new Map(files.map((f, i) => [f.path, i])));

  // ---- Runs of one ticket (REQ-026 AC10, AC11) ----

  /** Per hunk of the shown pull request: the pull request listed above it in its group with the same hunk, or null. */
  const repeatOf = $derived(entry && group ? repeats(group, entry) : []);
  /** Per hunk of the shown pull request: the pull request a repeated hunk without findings folds under, or null. */
  const foldsUnder = $derived(entry && group ? foldableRepeats(group, entry) : []);
  /** Names a hunk of the review currently shown, so a choice about it ends with a new review ("Run AI review again"). */
  const hunkKey = (e: BoardEntry, index: number) => `${e.pullRequestId}-${e.review?.reviewedAt ?? ''}-${index}`;

  /** Repeated hunks the reviewer unfolded, by `hunkKey`. */
  let unfolded = $state<Set<string>>(new Set());

  const repeatedFrom = (index: number) => repeatOf[index] ?? null;
  /** A repeated hunk without findings of its own: shown folded until the reviewer opens it. A decision never folds a hunk. */
  const isFoldableRepeat = (index: number) => (foldsUnder[index] ?? null) !== null;
  const isRepeatFolded = (e: BoardEntry, index: number) => isFoldableRepeat(index) && !unfolded.has(hunkKey(e, index));

  function toggleRepeat(e: BoardEntry, index: number) {
    const key = hunkKey(e, index);
    const next = new Set(unfolded);
    if (!next.delete(key)) next.add(key);
    unfolded = next;
  }

  /**
   * Whether a hunk's context and spec section starts open: with an open spec-deviation finding when the
   * hunk is first drawn. Kept per review, so deciding the finding does not close the section being read.
   */
  const specOpenAtStart = new Map<string, boolean>();
  function specStartsOpen(e: BoardEntry, index: number): boolean {
    const key = hunkKey(e, index);
    let open = specOpenAtStart.get(key);
    if (open === undefined) {
      open = e.findings.some((f) => f.hunkIndex === index && f.status === 'Open' && f.category === 'spec deviation');
      specOpenAtStart.set(key, open);
    }

    return open;
  }

  // ---- Keyboard (REQ-026 AC5) ----

  const fileId = (pullRequest: number, position: number) => `pr-${pullRequest}-file-${position}`;
  const hunkId = (pullRequest: number, index: number) => `pr-${pullRequest}-hunk-${index}`;

  /** The hunks of the shown pull request in page order (file by file), each with its file's position. */
  const allHunks = $derived(files.flatMap((file, position) => file.hunks.map((index) => ({ index, file: position }))));

  /** A hunk off screen: its file is viewed, or it repeats a run listed above. */
  const isFolded = (e: BoardEntry, index: number) => isViewed(e.pullRequestId, e.review?.hunks[index]?.filePath ?? '') || isRepeatFolded(e, index);

  /** The findings the keyboard can reach, in page order: those of hunks on screen. */
  const visible = $derived(
    entry === null
      ? []
      : allHunks.flatMap(({ index }, position) => {
          const e = entry;
          const hunk = e.review!.hunks[index];
          if (isFolded(e, index)) return [];
          const shown = new Set(parseHunk(hunk.diff).lines.map((l) => l.newLine));
          return e.findings
            .filter((f) => f.hunkIndex === index)
            .map((f) => ({
              finding: f,
              // A finding whose line is not in the diff is drawn above the lines, so it comes first (REQ-026 AC3).
              spot: { id: f.id, hunk: position, line: shown.has(f.line) ? f.line : UNPLACED, open: f.status === 'Open' }
            }));
        })
  );

  /** The file the keyboard stands on, by its position in `files`. */
  let currentFile = $state<number | null>(null);
  /** Where the keyboard stands: a finding, or the top of a hunk. Kept after its finding is decided. */
  let cursor = $state<Cursor | null>(null);
  const currentFinding = $derived(cursor === null || cursor.id < 0 ? null : cursor.id);

  // Another pull request, or a reload with fewer files ("Run AI review again"), starts the keyboard afresh.
  let keyboardFor: number | null = null;
  $effect(() => {
    if (keyboardFor !== chosenId || (currentFile !== null && currentFile >= files.length)) {
      keyboardFor = chosenId;
      currentFile = null;
      cursor = null;
    }
  });

  async function goToFile(position: number | null) {
    currentFile = position;
    if (position === null || entry === null) return;
    const first = allHunks.findIndex((h) => h.file === position);
    if (cursor === null || allHunks[cursor.hunk]?.file !== position) cursor = hunkTop(first);
    await tick();
    const element = document.getElementById(fileId(entry.pullRequestId, position));
    element?.focus({ preventScroll: true });
    element?.scrollIntoView({ block: 'start', behavior: 'smooth' });
  }

  async function goToFinding(spot: Spot | null) {
    if (spot === null) return;
    cursor = spot;
    currentFile = allHunks[spot.hunk]?.file ?? null;
    await tick();
    document.getElementById(`finding-${spot.id}`)?.scrollIntoView({ block: 'center', behavior: 'smooth' });
  }

  /** The finding `a` and `d` act on: the current one while it is on screen and open, else the first open one of the current file. */
  function targetFinding(): { finding: Finding; spot: Spot } | undefined {
    const current = visible.find((v) => v.finding.id === currentFinding && v.spot.open);
    return current ?? visible.find((v) => allHunks[v.spot.hunk]?.file === currentFile && v.spot.open);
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
        void goToFile(step(currentFile, files.length, 1));
        break;
      case 'k':
        void goToFile(step(currentFile, files.length, -1));
        break;
      case 'n':
        void goToFinding(nextOpen(visible.map((v) => v.spot), cursor));
        break;
      case 'a':
      case 'd':
        decideByKey(event.key === 'a');
        break;
      case 'r':
        if (entry && currentFile !== null && files[currentFile]) toggleViewed(entry.pullRequestId, files[currentFile].path);
        break;
      case 'u':
        setLayout(layout === 'unified' ? 'split' : 'unified');
        break;
      default:
        return;
    }
    event.preventDefault();
  }

  const openFindings = (e: BoardEntry) => e.findings.filter((f) => f.status === 'Open').length;
  /** The runs of a group with their comparison (REQ-026 AC10); a lone pull request has none. */
  const runsOf = (g: TicketGroup) => (g.entries.length > 1 ? compareRuns(g) : null);
</script>

<svelte:head><title>Review · Software Factory</title></svelte:head>
<svelte:window {onkeydown} />

<header class="page-head">
  <div class="page-title">
    <h1>Review</h1>
    <span class="tally">{plural(board.length, 'open pull request')}</span>
  </div>
  <p class="lead">Factory pull requests, riskiest files first. Decide on each finding; nothing reaches the pull request until you post it, and nothing is merged here.</p>
  <p class="lead review-how">Findings come from two independent AI reviewer passes; only what both find is kept. Accept or dismiss each one, then post the accepted ones as line comments.</p>
</header>


{#if problem}
  <p class="field-problem" role="alert">{problem}</p>
{/if}

{#snippet pullRequestRow(e: BoardEntry, promptVersion: string | null, same: number | null)}
  {@const chosen = e.pullRequestId === chosenId}
  {@const open = openFindings(e)}
  <li class:chosen>
    <a class="pr-row" href={href(e.pullRequestId)} aria-current={chosen ? 'page' : undefined} data-sveltekit-noscroll>
      <span class="mono pr-id">#{e.pullRequestId}</span>
      <span class="pr-title">
        {#if promptVersion !== null}<span class="mono">{promptVersion}</span>{/if}
        {e.title}
      </span>
      <span class="pr-progress">
        {#if e.review}
          <span class:none={open === 0}>{plural(open, 'open finding')}</span>
          <span class="muted">· {viewedCount(e)} of {plural(filesOf(e).length, 'file')} viewed</span>
          {#if same !== null}<span class="muted">· {same === 0 ? 'all hunks different' : `${plural(same, 'hunk')} the same as above`}</span>{/if}
        {:else}
          <span class="muted">No AI review yet</span>
        {/if}
      </span>
    </a>
  </li>
{/snippet}

{#if board.length === 0}
  <p class="panel empty-line">No open factory pull request. Successful runs open them; see the <a href="{base()}/implementation">latest runs</a>.</p>
{:else}
  <!-- ADR-28zk: the full width, a rail on the left with the pull requests and the shown one's file tree, the review beside it. -->
  <div class="review-page">
    <aside class="review-rail">
      <!-- REQ-026 AC14: every open pull request, the runs of one ticket together (AC10); one is shown beside. -->
      <nav class="panel pr-list" aria-labelledby="pr-list-title" bind:this={prList}>
        <h2 class="rail-head" id="pr-list-title">Pull requests</h2>
        <ol>
          {#each groups as g (g.ticketKey ?? `pr-${g.entries[0].pullRequestId}`)}
            {@const runs = runsOf(g)}
            {#if runs}
              <li class="pr-group">
                <div class="pr-group-head">
                  <span class="mono">{g.ticketKey}</span>
                  <span class="muted">{plural(g.entries.length, 'run')} of one ticket · <a href={pageHref('metrics', base())}>compare in the A/B comparisons</a></span>
                </div>
                <ol>
                  {#each g.entries as e, i (e.pullRequestId)}
                    {@render pullRequestRow(e, runs[i].promptVersion ?? 'unknown prompt', i === 0 ? null : runs[i].same)}
                  {/each}
                </ol>
              </li>
            {:else}
              {@render pullRequestRow(g.entries[0], null, null)}
            {/if}
          {/each}
        </ol>
      </nav>

      {#if entry?.review}
        {@const id = entry.pullRequestId}
        <!-- REQ-026 AC4: the files by folder, each with a viewed dot, its tier and its open findings. -->
        <nav class="panel files" aria-labelledby="files-title">
          <h2 class="rail-head" id="files-title">Files <span class="muted">{viewedCount(entry)} of {files.length} viewed</span></h2>
          <!-- A folder can stand in two bands (ADR-pr4m), so its first file names the group. -->
          {#each tree as g (g.files[0].path)}
            {#snippet fileRows()}
              <ul>
                {#each g.files as file (file.path)}
                  {@const position = positionOf.get(file.path) ?? 0}
                  {@const viewed = isViewed(id, file.path)}
                  <li>
                    <a
                      href="#{fileId(id, position)}"
                      class="file-row tier-{file.tier.toLowerCase()}"
                      class:viewed
                      class:current={currentFile === position}
                      aria-current={currentFile === position ? 'true' : undefined}
                      title={file.path}
                      onclick={(ev) => { ev.preventDefault(); void goToFile(position); }}
                    >
                      <span class="file-dot" class:filled={viewed} aria-hidden="true"></span>
                      <span class="mono file-name">{splitPath(file.path).name}<span class="sr-only">{viewed ? ', viewed' : ', not viewed'}</span></span>
                      <span class="tier">{file.tier}</span>
                      <span class="count" class:zero={file.openFindings === 0} title="Open findings"><span class="sr-only">Open findings: </span>{file.openFindings}</span>
                    </a>
                  </li>
                {/each}
              </ul>
            {/snippet}
            {#if g.folder}
              <details class="folder" open>
                <summary class="mono" title={g.folder}>{g.folder}</summary>
                {@render fileRows()}
              </details>
            {:else}
              {@render fileRows()}
            {/if}
          {/each}
        </nav>
      {/if}
    </aside>

    {#if entry}
      {@render review(entry)}
    {/if}
  </div>
{/if}

{#snippet review(entry: BoardEntry)}
  {@const id = entry.pullRequestId}
  {@const accepted = entry.findings.filter((f) => f.status === 'Accepted').length}
  {@const open = openFindings(entry)}
  <section class="review" id="pr-{id}" aria-labelledby="pr-{id}-title">
    <div class="section-head">
      <h2 class="review-title" id="pr-{id}-title"><span class="mono">#{id}</span> {entry.title}</h2>
      {#if entry.review}
        <span class="tally">{viewedCount(entry)} of {plural(files.length, 'file')} viewed</span>
      {/if}
    </div>
    <p class="review-meta">
      {#if entry.ticketKey}<span class="mono">{entry.ticketKey}</span><span>·</span>{/if}
      <span class="mono">{entry.fromBranch}</span> → <span class="mono">{entry.toBranch}</span>
      {#if entry.promptVersion}<span>· prompt <span class="mono">{entry.promptVersion}</span></span>{/if}
      {#if entry.review}
        <span>· {plural(entry.findings.length, 'finding')} kept</span>
        {#if entry.review.droppedFindings > 0}
          <span>· {entry.review.droppedFindings} dropped because only one reviewer pass found {entry.review.droppedFindings === 1 ? 'it' : 'them'}</span>
        {/if}
      {/if}
    </p>

    {#if main?.pullRequest === id}
      <p class="main-check" class:attention={main.text?.attention} aria-live="polite">
        {#if main.text === null}
          <span class="muted">Checking against main…</span>
        {:else}
          {#if main.text.attention}<Icon name="alert" />{/if}
          <span>{main.text.text}</span>
          {#each main.text.conflicts as path (path)}<span class="mono">{path}</span>{/each}
        {/if}
      </p>
    {/if}

    <div class="review-tools">
      <div class="actions">
        <button class="button quiet" disabled={busy} onclick={() => runReview(id)}>{entry.review ? 'Run AI review again' : 'Run AI review'}</button>
        {#if entry.review}<span class="muted">Replaces the open findings; decided ones stay.</span>{/if}
      </div>
      {#if entry.review}
        <div class="actions">
          {#if shown.hidden > 0}
            <label class="low-confidence">
              <input type="checkbox" bind:checked={showLow} />
              Show {plural(shown.hidden, 'low-confidence finding')}
            </label>
          {/if}
          <!-- REQ-026 AC2: one toggle for one on/off choice. -->
          <button class="button quiet layout-toggle" class:chosen={layout === 'split'} aria-pressed={layout === 'split'} title="Switch with u" onclick={() => setLayout(layout === 'split' ? 'unified' : 'split')}>
            <Icon name="columns" />Side by side
          </button>
          <details class="shortcuts">
            <summary>Keyboard shortcuts</summary>
            <dl>
              <dt><kbd>j</kbd> <kbd>k</kbd></dt><dd>Next and previous file</dd>
              <dt><kbd>n</kbd></dt><dd>Next open finding</dd>
              <dt><kbd>a</kbd> <kbd>d</kbd></dt><dd>Accept or dismiss the current finding and go to the next</dd>
              <dt><kbd>r</kbd></dt><dd>Mark the current file viewed</dd>
              <dt><kbd>u</kbd></dt><dd>Unified or side by side</dd>
            </dl>
          </details>
        </div>
      {/if}
    </div>

    {#if entry.review}
      {@const hunks = entry.review.hunks}
      <ol class="review-files">
        {#each files as file, position (file.path)}
          {@const viewed = isViewed(id, file.path)}
          <li class="panel review-file tier-{file.tier.toLowerCase()}" class:current={currentFile === position} class:viewed id={fileId(id, position)} tabindex="-1">
            <div class="file-head">
              <span class="tier">{file.tier}</span>
              <span class="mono path">{file.path}</span>
              {#if file.openFindings > 0}<span class="muted">{plural(file.openFindings, 'open finding')}</span>{/if}
              <!-- REQ-026 AC6: viewed is a state, so a checkbox. -->
              <label class="viewed-check">
                <input type="checkbox" checked={viewed} onchange={() => toggleViewed(id, file.path)} />
                Viewed
              </label>
            </div>
            <!-- REQ-4gb8 AC3: why the agent changed the file, in its own words: untrusted text, shown as text only. -->
            {#if notesFor(entry, file.path).length > 0}
              <div class="agent-notes">
                {#each notesFor(entry, file.path) as note, i (i)}
                  <p class="agent-note"><span class="agent-note-label">{noteLabel(note)}</span> {#each noteParts(note.why, file.path) as part, p (p)}{#if part.kind === 'text'}{part.text}{:else}<code>{#each part.tokens as token, t (t)}{#if token.kind === 'plain'}{token.text}{:else}<span class="tok-{token.kind}">{token.text}</span>{/if}{/each}</code>{/if}{/each}</p>
                {/each}
              </div>
            {/if}
            {#if !viewed}
              {#each file.hunks as index (index)}
                {@const hunk = hunks[index]}
                {@const findings = entry.findings.filter((f) => f.hunkIndex === index)}
                {@const repeated = repeatedFrom(index)}
                {@const repeatFolded = isRepeatFolded(entry, index)}
                <div class="hunk" class:reviewed={repeatFolded} id={hunkId(id, index)}>
                  {#if hunk.contextName.length > 0 || (repeated !== null && isFoldableRepeat(index))}
                    <div class="hunk-head">
                      {#if hunk.contextName.length > 0}<span class="mono member">{hunk.contextName}</span>{/if}
                      {#if repeated !== null && isFoldableRepeat(index)}
                        <span class="hunk-buttons">
                          <span class="repeat">Same as in <a href={href(repeated)} class="mono">#{repeated}</a></span>
                          <button class="button quiet" aria-expanded={!repeatFolded} onclick={() => toggleRepeat(entry, index)}>{repeatFolded ? 'Show' : 'Fold'}</button>
                        </span>
                      {/if}
                    </div>
                  {/if}
                  {#if !repeatFolded}
                    <p class="hunk-why">
                      {tierText(hunk)}
                      {#each [...hunk.signals, ...hunk.categories] as signal, i (i)}
                        <span class="signal">{signal}</span>
                      {/each}
                    </p>

                    <DiffView path={hunk.filePath} diff={hunk.diff} {findings} {layout} {busy} {currentFinding} ondecide={decide} />

                    <details class="hunk-code" open={specStartsOpen(entry, index)}>
                      <summary>Context and spec section</summary>
                      <h3 class="code-title">{hunk.contextName.length > 0 ? `Context: ${hunk.contextName}` : 'Context'}</h3>
                      <CodeBlock path={hunk.filePath} text={hunk.context} numbered />
                      <h3 class="code-title">Spec section given to the reviewer</h3>
                      <CodeBlock path="spec.md" text={hunk.specSection} />
                    </details>
                  {/if}
                </div>
              {/each}
            {/if}
          </li>
        {/each}
      </ol>

      {@const orphans = entry.findings.filter((f) => f.hunkIndex < 0 || f.hunkIndex >= hunks.length)}
      {#if orphans.length > 0}
        <div class="panel review-file" id="pr-{id}-orphans">
          <div class="file-head"><span class="tier">Earlier findings</span></div>
          <p class="hunk-why">Decided before the last review; their file is no longer in the diff.</p>
          <ul class="findings">
            {#each orphans as finding (finding.id)}
              {@const serious = finding.severity === 'Critical' || finding.severity === 'Major'}
              <li class="finding-row status-{finding.status.toLowerCase()}">
                <div class="finding-body">
                  <p class="finding-head">
                    <span class="state severity" class:bad={serious}>{finding.severity}</span>
                    <span class="finding-category">{finding.category} · <span class="mono">{finding.filePath} line {finding.line}</span></span>
                  </p>
                  <p class="reason">{finding.reason}</p>
                </div>
                <div class="decision"><span class="state" class:filled={finding.status !== 'Dismissed'}>{finding.status}</span></div>
              </li>
            {/each}
          </ul>
        </div>
      {/if}

      <!-- REQ-026 AC12: posting comes after the decisions and stays in view once something is accepted. -->
      <!-- REQ-nj7d AC2, AC7: the factory can fix the accepted findings on the same pull request instead. -->
      {@const offer = fixOffer(entry)}
      <div class="post-bar" class:ready={accepted > 0 || offer.button !== null}>
        <span class="post-status">
          {#if accepted > 0}
            {plural(accepted, 'accepted finding')} ready{open > 0 ? `, ${open} still open` : ''}.
          {:else if offer.button}
            {plural(entry.fix?.leftToFix ?? 0, 'posted finding')} not fixed yet.
          {:else if open > 0}
            No finding accepted yet: {plural(open, 'open finding')} to decide. Accepted findings are posted or fixed from here.
          {:else if entry.findings.length > 0}
            Nothing to post: every finding is decided.
          {:else}
            Nothing to post: the reviewers agreed on no finding.
          {/if}
          {#if offer.latest}
            <span class="fix-run">Review fix <a href={pageHref(`implementation/${offer.latest.runId}`, base())}>run {offer.latest.runId}</a>: {offer.latest.state}.</span>
          {/if}
          {#if offer.button && offer.refusal}<span class="muted">{offer.refusal}.</span>{/if}
        </span>
        {#if offer.button || accepted > 0}
          <span class="post-actions">
            {#if offer.button}
              <button class="button" id="fix-{id}" disabled={busy || !offer.enabled} title="One run addresses the findings and adds a commit to this pull request" onclick={() => fix(id)}>{offer.button}</button>
            {/if}
            {#if accepted > 0}
              <button class="button primary" id="post-{id}" disabled={busy} onclick={() => post(id)}>Post {plural(accepted, 'accepted finding')} to the pull request</button>
            {/if}
          </span>
        {/if}
      </div>
    {:else}
      <p class="panel empty-line">No AI review yet. "Run AI review" reviews each hunk twice and keeps the findings both passes agree on.</p>
    {/if}
  </section>
{/snippet}
