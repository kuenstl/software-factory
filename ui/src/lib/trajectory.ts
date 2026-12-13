// A run's trajectory as a reader follows it (REQ-006 AC12): the JSON lines the executors write, read into
// typed entries and grouped so the agent's messages stand out and runs of tool calls fold into one row.
// Everything stays plain text; the page renders it as text only (QUAL-004).
import { thousands } from './format';

/** One tool call the policy decided on: what it ran or touched, and whether it was allowed. */
export interface ToolCall {
  tool: string;
  /** The shell command, if the tool ran one. */
  command: string | null;
  /** The file or folder it read, searched or wrote, if any; relative to the repository when the executor could say. */
  path: string | null;
  /** What a search looked for (a glob or a regular expression), if it was one. */
  pattern: string | null;
  allowed: boolean;
  reason: string | null;
}

/** One line of the trajectory, read. `seq` is its number in the whole trajectory, `at` its time if written. */
export type TrajectoryEntry =
  | { kind: 'message'; text: string }
  | { kind: 'tool'; call: ToolCall }
  | { kind: 'tool-start'; tool: string }
  | { kind: 'usage'; total: number }
  | { kind: 'error'; text: string }
  | { kind: 'stopped'; text: string }
  | { kind: 'note'; label: string; text: string }
  | { kind: 'raw'; text: string };

/** A trajectory as it is shown: messages, errors and notes stand alone; consecutive tool calls fold together. */
export type TrajectoryItem =
  | { kind: 'entry'; entry: Exclude<TrajectoryEntry, { kind: 'tool' | 'tool-start' | 'usage' }> }
  | { kind: 'tools'; calls: ToolCall[]; denied: number; tokens: number | null };

const text = (value: unknown): string | null => (typeof value === 'string' && value.length > 0 ? value : null);

/** Reads one JSON line of the trajectory; a line that is not one of the known shapes stays raw. */
export function readEntry(line: string): TrajectoryEntry {
  let parsed: unknown;
  try {
    parsed = JSON.parse(line);
  } catch {
    return { kind: 'raw', text: line };
  }

  if (parsed === null || typeof parsed !== 'object' || Array.isArray(parsed)) {
    return { kind: 'raw', text: line };
  }

  const entry = parsed as Record<string, unknown>;
  const kind = entry.kind;
  if (kind === 'tool' && typeof entry.tool === 'string') {
    return {
      kind: 'tool',
      call: { tool: entry.tool, command: text(entry.command), path: text(entry.path), pattern: text(entry.pattern), allowed: entry.allowed !== false, reason: text(entry.reason) }
    };
  }

  if (kind === 'usage' && typeof entry.total === 'number') {
    return { kind: 'usage', total: entry.total };
  }

  if (typeof kind === 'string' && typeof entry.text === 'string') {
    switch (kind) {
      case 'assistant':
        return { kind: 'message', text: entry.text };
      case 'tool-start':
        return { kind: 'tool-start', tool: entry.text };
      case 'error':
        return { kind: 'error', text: entry.text };
      case 'stopped':
        return { kind: 'stopped', text: entry.text };
      default:
        return { kind: 'note', label: kind, text: entry.text };
    }
  }

  if (typeof entry.step === 'string') {
    return { kind: 'note', label: entry.source === 'orchestrator' ? 'factory' : 'step', text: entry.step };
  }

  return { kind: 'raw', text: line };
}

/**
 * Groups the entries for reading. Tool calls, tool starts and usage reports between two other entries become one
 * group; a tool start is dropped when the group holds the call it started (the same tool), so no call shows twice.
 * A tool start without its call (the agent stopped before the policy decided) stays in the group as a call.
 */
export function groupTrajectory(entries: TrajectoryEntry[]): TrajectoryItem[] {
  const items: TrajectoryItem[] = [];
  let calls: ToolCall[] = [];
  let pendingStarts: string[] = [];
  let tokens: number | null = null;

  const flush = () => {
    const all = [...calls, ...pendingStarts.map((tool): ToolCall => ({ tool, command: null, path: null, pattern: null, allowed: true, reason: null }))];
    if (all.length > 0 || tokens !== null) {
      items.push({ kind: 'tools', calls: all, denied: all.filter((c) => !c.allowed).length, tokens });
    }
    calls = [];
    pendingStarts = [];
    tokens = null;
  };

  for (const entry of entries) {
    switch (entry.kind) {
      case 'tool': {
        const started = pendingStarts.indexOf(entry.call.tool);
        if (started >= 0) pendingStarts.splice(started, 1);
        calls.push(entry.call);
        break;
      }
      case 'tool-start':
        pendingStarts.push(entry.tool);
        break;
      case 'usage':
        tokens = entry.total;
        break;
      default:
        flush();
        items.push({ kind: 'entry', entry });
    }
  }

  flush();
  return items;
}

/** Counts for the line above the trajectory. */
export interface TrajectoryCounts {
  messages: number;
  toolCalls: number;
  denied: number;
  errors: number;
}

export function countTrajectory(items: TrajectoryItem[]): TrajectoryCounts {
  const counts: TrajectoryCounts = { messages: 0, toolCalls: 0, denied: 0, errors: 0 };
  for (const item of items) {
    if (item.kind === 'tools') {
      counts.toolCalls += item.calls.length;
      counts.denied += item.denied;
    } else if (item.entry.kind === 'message') {
      counts.messages++;
    } else if (item.entry.kind === 'error') {
      counts.errors++;
    }
  }
  return counts;
}

/** A fold's head: "4 tool calls: bash ×3, edit · 1 denied · 12,345 tokens so far". */
export function toolGroupTitle(item: Extract<TrajectoryItem, { kind: 'tools' }>): string {
  const byTool = new Map<string, number>();
  for (const call of item.calls) byTool.set(call.tool, (byTool.get(call.tool) ?? 0) + 1);
  const names = [...byTool].map(([tool, n]) => (n > 1 ? `${tool} ×${n}` : tool)).join(', ');
  const parts = [item.calls.length === 0 ? 'Token usage' : `${item.calls.length} tool ${item.calls.length === 1 ? 'call' : 'calls'}${names ? `: ${names}` : ''}`];
  if (item.denied > 0) parts.push(`${item.denied} denied`);
  if (item.tokens !== null) parts.push(`${thousands(item.tokens)} tokens so far`);
  return parts.join(' · ');
}

/**
 * A path cut into its folders and its name, each folder keeping its slash: "src/A/B.cs" gives "src/", "A/", "B.cs".
 * The page lets a long path wrap only between these pieces, never inside a name such as "run-9".
 */
export function pathSegments(path: string): string[] {
  const segments: string[] = [];
  let start = 0;
  for (let i = 0; i < path.length; i++) {
    if (path[i] === '/' || path[i] === '\\') {
      segments.push(path.slice(start, i + 1));
      start = i + 1;
    }
  }
  if (start < path.length) segments.push(path.slice(start));
  return segments.length > 0 ? segments : [path];
}
