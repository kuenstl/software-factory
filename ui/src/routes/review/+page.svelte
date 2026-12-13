<script lang="ts">
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { plural } from '#lib/format.ts';
  import { fileList } from '#lib/diff.ts';
  import { base } from '#lib/paths.ts';
  import { pageHref } from '#lib/routes.ts';
  import { byConfidence } from '#lib/review-confidence.ts';
  import { compareRuns, groupByTicket, type TicketGroup } from '#lib/review-groups.ts';
  import { browserStore, loadMarks } from '#lib/review-marks.ts';
  import { legacyChoice, pullRequestHref } from '#lib/review-select.ts';
  import type { BoardEntry } from '#lib/types.ts';
  import type { PageData } from './$types';

  // The review list (REQ-026 AC14, ADR-jy5y): every open factory pull request; each opens on its own page.
  let { data }: { data: PageData } = $props();
  /** Counts as the pull request's page shows them first: without the low-confidence findings (REQ-007 AC14). */
  const shown = $derived(byConfidence(data.board, false));
  /** The runs of one ticket together (REQ-026 AC10). */
  const groups = $derived(groupByTicket(shown.board));
  const board = $derived(groups.flatMap((g) => g.entries));
  const href = (pullRequest: number) => pullRequestHref(pageHref('review', base()), pullRequest);

  // Older links ended in `#pr-<id>`: they open that pull request's page.
  $effect(() => {
    const chosen = legacyChoice({ hash: page.url.hash, searchParams: new URLSearchParams() });
    if (chosen !== null) void goto(href(chosen), { replaceState: true });
  });

  const store = browserStore();
  const filesOf = (e: BoardEntry) => (e.review ? fileList(e.review.hunks, e.findings) : []);
  /** Viewed files that are still in the review: marks of files gone from the diff do not count (REQ-026 AC6). */
  function viewedCount(e: BoardEntry): number {
    if (!e.review) return 0;
    const marks = loadMarks(store, e.pullRequestId, e.review.reviewedAt);
    return filesOf(e).filter((f) => marks.has(f.path)).length;
  }

  const openFindings = (e: BoardEntry) => e.findings.filter((f) => f.status === 'Open').length;
  /** The runs of a group with their comparison (REQ-026 AC10); a lone pull request has none. */
  const runsOf = (g: TicketGroup) => (g.entries.length > 1 ? compareRuns(g) : null);
</script>

<svelte:head><title>Review · Software Factory</title></svelte:head>

<header class="page-head">
  <div class="page-title">
    <h1>Review</h1>
    <span class="tally">{plural(board.length, 'open pull request')}</span>
  </div>
  <p class="lead">Factory pull requests, riskiest files first. Decide on each finding; nothing reaches the pull request until you post it, and nothing is merged here.</p>
  <p class="lead review-how">Findings come from two independent AI reviewer passes; only what both find is kept. Accept or dismiss each one, then post the accepted ones as line comments.</p>
</header>

{#snippet pullRequestRow(e: BoardEntry, promptVersion: string | null, same: number | null)}
  {@const open = openFindings(e)}
  <li>
    <a class="pr-row" href={href(e.pullRequestId)}>
      <span class="mono pr-id">#{e.pullRequestId}</span>
      <span class="pr-title">
        {#if promptVersion !== null}<span class="mono">{promptVersion}</span>{/if}
        {e.title}
      </span>
      <span class="pr-branch mono muted">{e.fromBranch} → {e.toBranch}</span>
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
  <!-- REQ-026 AC14: every open pull request, the runs of one ticket together (AC10). -->
  <nav class="panel pr-list review-list" aria-labelledby="pr-list-title">
    <h2 class="sr-only" id="pr-list-title">Pull requests</h2>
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
{/if}
