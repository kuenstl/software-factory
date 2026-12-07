<!-- Marks a page whose feature is planned for a later milestone (docs/IMPLEMENTATION.md). -->
<script lang="ts">
  import Icon from './Icon.svelte';

  let { feature, milestone, requirement }: { feature: string; milestone: number; requirement: string } = $props();
</script>

<p class="notice">
  <Icon name="info" />
  <span><strong>Not built yet:</strong> {feature}, planned for milestone {milestone} ({requirement}).</span>
</p>
