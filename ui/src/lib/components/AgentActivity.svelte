<!--
  The agent's turn while it is being written (REQ-002 AC29, ADR-0082): what the factory asked the agent
  to do ("Reading the code") and its latest tool use ("Reading src/Thermostat.cs"), instead of a bare
  "Thinking…". Only the step is announced; the detail and the time change too often for a screen reader.
-->
<script lang="ts">
  import { elapsed, followActivity, type AgentActivity } from '#lib/activity.ts';
  import FactoryMark from './FactoryMark.svelte';

  let { key }: { key: string } = $props();

  let activity = $state<AgentActivity | null>(null);
  let seconds = $state(0);

  $effect(() => {
    const since = Date.now();
    activity = null;
    seconds = 0;
    const stop = followActivity(key, (seen) => (activity = seen));
    const clock = setInterval(() => (seconds = (Date.now() - since) / 1000), 1000);
    return () => {
      stop();
      clearInterval(clock);
    };
  });
</script>

<div class="message agent thinking" id="agent-activity">
  <span class="avatar" aria-hidden="true"><FactoryMark /></span>
  <div class="activity">
    <p role="status">{activity?.step ?? 'Thinking'}<span class="dots" aria-hidden="true"><span>.</span><span>.</span><span>.</span></span></p>
    {#if activity?.detail || seconds >= 3}
      <p class="activity-detail" id="agent-activity-detail">
        {#if activity?.detail}<span class="activity-action">{activity.detail}</span>{/if}
        {#if activity && activity.actions > 1}<span>{activity.actions} steps</span>{/if}
        {#if seconds >= 3}<span>{elapsed(seconds)}</span>{/if}
      </p>
    {/if}
  </div>
</div>
