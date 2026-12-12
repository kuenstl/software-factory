<!--
  A new feature starts in the chat, with no form (REQ-037 AC7, ADR-0058): the developer's first message
  starts the refinement, and the agent names the feature once the idea is agreed (AC14).
-->
<script lang="ts">
  import { page } from '$app/state';
  import { goto } from '$app/navigation';
  import { activityHeader, newActivityKey } from '#lib/activity.ts';
  import { attempt, send } from '#lib/api.ts';
  import { mentions } from '#lib/context.ts';
  import AgentActivity from '#lib/components/AgentActivity.svelte';
  import FactoryMark from '#lib/components/FactoryMark.svelte';
  import Breadcrumb from '#lib/components/Breadcrumb.svelte';
  import Icon from '#lib/components/Icon.svelte';
  import Sentence from '#lib/components/Sentence.svelte';
  import { base } from '#lib/paths.ts';
  import { trackerName } from '#lib/tracker.ts';
  import type { Refinement } from '#lib/types.ts';

  // Jira or GitHub Issues (REQ-039 AC10).
  const tracker = $derived(trackerName(page.data.me));

  let answer = $state('');
  let problem = $state<string | null>(null);
  let busy = $state(false);
  /** The first message on its way, shown in the conversation until the refinement is there. */
  let pending = $state<string | null>(null);
  /** The key the agent reports under while the first message is on its way (REQ-002 AC29). */
  let activityKey = $state('');
  let answerBox = $state<HTMLTextAreaElement>();

  const canSend = $derived(!busy && answer.trim() !== '');
  /** The issues the message names; the API adds them to the context (REQ-037 AC12). */
  const named = $derived(mentions(answer));

  // The answer box grows with its text; where CSS cannot size it (field-sizing), this does.
  const sizedByCss = typeof CSS !== 'undefined' && CSS.supports('field-sizing', 'content');
  $effect(() => {
    void answer;
    const box = answerBox;
    if (box && !sizedByCss) {
      box.style.height = 'auto';
      box.style.height = `${box.scrollHeight}px`;
    }
  });

  $effect(() => answerBox?.focus());

  /** Enter sends, Shift+Enter starts a new line; a touch keyboard's Enter always starts a new line (REQ-002 AC14). */
  function keydown(event: KeyboardEvent) {
    if (event.key !== 'Enter' || event.shiftKey || event.isComposing || window.matchMedia('(pointer: coarse)').matches) {
      return;
    }

    event.preventDefault();
    if (canSend) {
      (event.currentTarget as HTMLTextAreaElement).form?.requestSubmit();
    }
  }

  /** Starts the refinement with the first message; the Jira issue is created only on approval (REQ-037 AC7, AC8). */
  async function begin(event: SubmitEvent) {
    event.preventDefault();
    if (!canSend) {
      return;
    }

    const typed = answer;
    busy = true;
    problem = null;
    pending = typed;
    activityKey = newActivityKey();
    answer = '';
    let started: Refinement | undefined;
    const refused = await attempt(async () => (started = await send<Refinement>('POST', '/refinements/new', { idea: typed }, fetch, activityHeader(activityKey))));
    if (refused !== null || !started) {
      pending = null;
      busy = false;
      problem = refused;
      answer = typed;
      return;
    }

    await goto(`${base()}/refinement/new/${started.id}`);
  }
</script>

<svelte:head><title>New feature · Software Factory</title></svelte:head>

<div class="refine chat-page">
  <div class="chat-head">
    <header class="page-head">
      <Breadcrumb section="refinement" current="New feature" />
      <div class="page-title">
        <h1>New feature</h1>
        <span class="tally">Not started</span>
      </div>
      <p class="lead">An idea without a {tracker} ticket yet. The agent asks before it writes; the {tracker} issue is created when you approve the spec.</p>
    </header>
  </div>

  <div class="refine-body">
    <div class="refine-main">
      <section class="chat" aria-labelledby="conversation-heading">
        <h2 id="conversation-heading" class="sr-only">Conversation</h2>
        <div class="thread" role="log" aria-label="Conversation">
          <ol class="messages" id="messages">
            <li class="message agent">
              <span class="avatar" aria-hidden="true"><FactoryMark /></span>
              <span class="sr-only">Agent:</span>
              <div class="turn">
                <p>What do you have in mind? Describe the feature in a sentence or two. I ask before I write anything, and I name the feature from its goal.</p>
              </div>
            </li>
          </ol>
          {#if pending !== null}
            <div class="pending" id="pending">
              <div class="message you"><span class="sr-only">You:</span><p><Sentence text={pending} /></p></div>
              <AgentActivity key={activityKey} />
            </div>
          {/if}
        </div>

        <form class="composer" onsubmit={begin}>
          <div class="composer-head sr-only">
            <label for="answer">Your idea</label>
          </div>
          <div class="composer-box">
            <textarea
              id="answer"
              rows="1"
              bind:this={answerBox}
              bind:value={answer}
              onkeydown={keydown}
              disabled={busy}
              placeholder="For example: keep the pipes from freezing while the residents are away"
              aria-describedby="composer-hint"
            ></textarea>
            <button class="send" type="submit" id="send" aria-label="Send" title="Send" disabled={!canSend}><Icon name="arrow-up" /></button>
          </div>
          {#if problem}
            <p class="field-problem" role="alert">{problem}</p>
          {/if}
          <p class="composer-hint" id="composer-hint">
            {#if named.length > 0}
              <span class="named" id="named">Looks up {named.join(', ')} when sent; what exists joins the context.</span>
            {/if}
            Enter to send, Shift+Enter for a new line. Files can be added once the chat has started.
          </p>
        </form>
      </section>
    </div>
  </div>
</div>
