<!-- Blocks of a Markdown document (REQ-039 AC11), rendered as elements from the tree `parseMarkdown` builds;
     never inserted as raw HTML (QUAL-004). Headings start at <h3>, below the page's own headings.
     Fenced code of a known language is highlighted as the review board highlights code (REQ-034 AC13). -->
<script lang="ts">
  import type { Block } from '#lib/markdown.ts';
  import MarkdownBlocks from '#lib/components/markdown/MarkdownBlocks.svelte';
  import MarkdownInline from '#lib/components/markdown/MarkdownInline.svelte';
  import CodeBlock from '#lib/components/CodeBlock.svelte';
  import { languageOfFence } from '#lib/syntax.ts';

  let { blocks }: { blocks: Block[] } = $props();
</script>

{#each blocks as block, b (b)}
  {#if block.kind === 'heading'}
    <svelte:element this={`h${Math.min(block.level + 2, 6)}`} class="md-h{block.level}"><MarkdownInline inlines={block.inlines} /></svelte:element>
  {:else if block.kind === 'paragraph'}
    <p><MarkdownInline inlines={block.inlines} /></p>
  {:else if block.kind === 'code'}
    {@const language = languageOfFence(block.language)}
    {#if language}<CodeBlock {language} text={block.text} />{:else}<pre><code>{block.text}</code></pre>{/if}
  {:else if block.kind === 'rule'}
    <hr />
  {:else if block.kind === 'quote'}
    <blockquote><MarkdownBlocks blocks={block.children} /></blockquote>
  {:else if block.kind === 'list'}
    {#snippet items()}
      {#each block.items as item, n (n)}
        <li class:task={item.checked !== null}>
          {#if item.checked !== null}<input type="checkbox" checked={item.checked} disabled aria-label={item.checked ? 'Done' : 'Open'} />{/if}
          <MarkdownInline inlines={item.inlines} />
          {#if item.children.length > 0}<MarkdownBlocks blocks={item.children} />{/if}
        </li>
      {/each}
    {/snippet}
    {#if block.ordered}<ol start={block.start}>{@render items()}</ol>{:else}<ul>{@render items()}</ul>{/if}
  {:else if block.kind === 'table'}
    <div class="md-table">
      <table>
        <thead>
          <tr>
            {#each block.header as cell, c (c)}<th style:text-align={block.align[c]}><MarkdownInline inlines={cell} /></th>{/each}
          </tr>
        </thead>
        <tbody>
          {#each block.rows as row, r (r)}
            <tr>
              {#each row as cell, c (c)}<td style:text-align={block.align[c]}><MarkdownInline inlines={cell} /></td>{/each}
            </tr>
          {/each}
        </tbody>
      </table>
    </div>
  {/if}
{/each}
