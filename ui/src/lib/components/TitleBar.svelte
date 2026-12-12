<!-- The desktop app's title bar (REQ-017 AC10, ADR-0069): the window has no system bar, so this one
     carries Minimize, Maximize and Close and drags the window. No title: the sidebar's brand names the
     app, and the page's <title> names the window in the taskbar. -->
<script lang="ts">
  import Icon from '#lib/components/Icon.svelte';
  import type { DesktopWindow } from '#lib/desktop.ts';
  import { onMount } from 'svelte';

  let { controls }: { controls: DesktopWindow } = $props();
  let maximized = $state(false);

  const refresh = () => void controls.isMaximized().then((value) => (maximized = value), () => {});
  onMount(() => {
    refresh();
    window.addEventListener('resize', refresh);
    return () => window.removeEventListener('resize', refresh);
  });
</script>

<!-- "deep": the whole bar drags the window and a double click maximizes it; the buttons do not. -->
<header class="titlebar" data-tauri-drag-region="deep">
  <div class="window-controls">
    <button type="button" class="window-control" aria-label="Minimize" title="Minimize" onclick={() => void controls.minimize()}><Icon name="minus" /></button>
    <button type="button" class="window-control" aria-label={maximized ? 'Restore' : 'Maximize'} title={maximized ? 'Restore' : 'Maximize'} onclick={() => void controls.toggleMaximize().then(refresh)}>
      <Icon name={maximized ? 'restore' : 'square'} />
    </button>
    <button type="button" class="window-control close" aria-label="Close" title="Close" onclick={() => void controls.close()}><Icon name="x" /></button>
  </div>
</header>
