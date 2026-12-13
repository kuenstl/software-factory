<!--
  A run's trajectory for reading (REQ-006 AC12): the agent's messages as Markdown, errors and stops called out,
  and each run of tool calls folded into one row that names the tools and any denied call; shell commands are
  highlighted. The raw lines stay one fold away. Everything the agent wrote is text only (QUAL-004).
-->
<script lang="ts">
  import { parseMarkdown } from '#lib/markdown.ts';
  import { languageOf } from '#lib/syntax.ts';
  import { countTrajectory, groupTrajectory, pathSegments, readEntry, toolGroupTitle } from '#lib/trajectory.ts';
  import { trajectoryLine } from '#lib/format.ts';
  import CodeBlock from './CodeBlock.svelte';
  import MarkdownBlocks from './markdown/MarkdownBlocks.svelte';

  let {
    lines,
    id,
    live = false
  }: {
    /** The trajectory's JSON lines, oldest first. */
    lines: string[];
    id: string;
    /** The run is still running: the list keeps to its end while the reader is there. */
    live?: boolean;
  } = $props();

  const items = $derived(groupTrajectory(lines.map(readEntry)));
  const counts = $derived(countTrajectory(items));
  const shell = languageOf('command.sh');
  const cleanStop = (text: string) => /^(finished|succeeded|completed)$/i.test(text.trim());

  // "Expand all" and "Collapse all" set every fold at once; the reader can still open or close one by one.
  let expanded = $state(false);

  // A live list stays at its end while the reader is there; scrolled up, it stays put.
  let list = $state<HTMLOListElement>();
  let atEnd = true;
  function onScroll() {
    if (list) atEnd = list.scrollTop + list.clientHeight >= list.scrollHeight - 4;
  }
  $effect(() => {
    void items;
    if (live && list && atEnd) list.scrollTop = list.scrollHeight;
  });
</script>

<div class="trajectory-tools">
  <p class="detail" id="{id}-counts">
    {counts.messages} {counts.messages === 1 ? 'message' : 'messages'} · {counts.toolCalls} tool {counts.toolCalls === 1 ? 'call' : 'calls'}{#if counts.denied > 0}{' · '}<span class="denied">{counts.denied} denied</span>{/if}{#if counts.errors > 0}{' · '}<span class="denied">{counts.errors} {counts.errors === 1 ? 'error' : 'errors'}</span>{/if}
  </p>
  <div class="actions">
    <button class="button quiet" type="button" onclick={() => (expanded = true)}>Expand all</button>
    <button class="button quiet" type="button" onclick={() => (expanded = false)}>Collapse all</button>
  </div>
</div>

<ol class="panel trajectory" class:live {id} bind:this={list} onscroll={onScroll}>
  {#each items as item, i (i)}
    {#if item.kind === 'tools'}
      <li class="t-tools" class:has-denied={item.denied > 0}>
        {#if item.calls.length === 0}
          <p class="t-usage">{toolGroupTitle(item)}</p>
        {:else}
          <details open={expanded}>
            <summary><span class="t-label">Tools</span><span class="t-title">{toolGroupTitle(item)}</span></summary>
            <ul class="t-calls">
              {#each item.calls as call, c (c)}
                <li class:denied-call={!call.allowed}>
                  <span class="t-tool mono" title={call.tool}>{call.tool}</span>
                  <div class="t-what">
                    {#if call.command}
                      <CodeBlock language={shell} text={call.command} />
                    {:else}
                      {#if call.pattern}<code class="t-pattern">{call.pattern}</code>{/if}
                      {#if call.path && !(call.pattern && call.path === '.')}
                        {#if call.pattern}<span class="t-in">in</span>{/if}
                        <!-- A path wraps only between its folders, never inside a name. -->
                        <span class="mono t-path">{#each pathSegments(call.path) as segment, s (s)}<span class="t-seg">{segment}</span>{/each}</span>
                      {/if}
                    {/if}
                    {#if !call.allowed}<span class="state bad">denied{call.reason ? `: ${call.reason}` : ''}</span>{/if}
                  </div>
                </li>
              {/each}
            </ul>
          </details>
        {/if}
      </li>
    {:else if item.entry.kind === 'message'}
      <li class="t-message">
        <span class="t-label">Agent</span>
        <div class="markdown-body t-body"><MarkdownBlocks blocks={parseMarkdown(item.entry.text)} /></div>
      </li>
    {:else if item.entry.kind === 'error' || item.entry.kind === 'stopped'}
      <!-- An error, or a stop that is not a normal finish (a time-out, a turn limit), is called out; a finish is not. -->
      <li class={item.entry.kind === 'error' || !cleanStop(item.entry.text) ? 't-alert' : 't-note t-end'}>
        <span class="t-label">{item.entry.kind === 'error' ? 'Error' : 'Stopped'}</span>
        <span class="t-body">{item.entry.text}</span>
      </li>
    {:else if item.entry.kind === 'note'}
      <li class="t-note">
        <span class="t-label">{item.entry.label}</span>
        <span class="t-body">{item.entry.text}</span>
      </li>
    {:else}
      <li class="t-note"><span class="t-label">Raw</span><span class="t-body mono">{item.entry.text}</span></li>
    {/if}
  {/each}
</ol>

<details class="raw-fold">
  <summary><span class="toggle">Raw lines</span></summary>
  <div class="run-text"><pre id="{id}-raw">{lines.map(trajectoryLine).join('\n')}</pre></div>
</details>
