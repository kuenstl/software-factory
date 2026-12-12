<!-- A task's test or check (REQ-034 AC13). A test name reads as a sentence with its inputs as values,
     the full name in mono below it, breaking at its dots and underscores; any other check renders Markdown,
     so `code`, lists and emphasis read as such (REQ-034 AC13). -->
<script lang="ts">
  import { nameParts, parseCheck } from '#lib/plan.ts';
  import PlanText from '#lib/components/PlanText.svelte';

  let { text }: { text: string } = $props();

  const check = $derived(parseCheck(text));
</script>

{#if check.kind === 'test'}
  <span class="test-check">
    <span class="test-line">
      <span class="test-sentence">{check.sentence}</span>
      {#if check.inputs.length > 0}
        <span class="test-inputs">
          {#each check.inputs as input, i (i)}<span class="test-input">{input}</span>{/each}
        </span>
      {/if}
    </span>
    <code class="test-name">{#each nameParts(`${check.testClass}.${check.method}`) as part, i (i)}{part}<wbr />{/each}</code>
  </span>
{:else}
  <PlanText text={check.text} />
{/if}
