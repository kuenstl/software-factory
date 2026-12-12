// The runs of one ticket on the review board, side by side (REQ-026 AC10, AC11): pure, so it is
// tested apart from the page.

import type { BoardEntry, Hunk } from './types';

/** The open pull requests of one ticket, in board order. A pull request whose run is unknown stands alone. */
export interface TicketGroup {
  /** The ticket key, or `null` for a pull request whose run the factory no longer knows. */
  ticketKey: string | null;
  entries: BoardEntry[];
}

/** Groups the board by ticket; a group stands where its first pull request stood. */
export function groupByTicket(board: BoardEntry[]): TicketGroup[] {
  const groups: TicketGroup[] = [];
  const byKey = new Map<string, TicketGroup>();
  for (const entry of board) {
    const key = entry.ticketKey;
    const known = key === null ? undefined : byKey.get(key);
    if (known) {
      known.entries.push(entry);
      continue;
    }

    const group: TicketGroup = { ticketKey: key, entries: [entry] };
    groups.push(group);
    if (key !== null) byKey.set(key, group);
  }

  return groups;
}

const sameHunk = (a: Hunk, b: Hunk) => a.filePath === b.filePath && a.diff.trim() === b.diff.trim();

/**
 * For each hunk of `entry`, the pull request shown above it in the same group with the same file and
 * diff, or `null`. Only earlier entries count, so the first run of a ticket is always read in full.
 */
export function repeats(group: TicketGroup, entry: BoardEntry): (number | null)[] {
  const position = group.entries.indexOf(entry);
  const earlier = group.entries.slice(0, Math.max(0, position));
  return (entry.review?.hunks ?? []).map((hunk) => earlier.find((e) => e.review?.hunks.some((h) => sameHunk(h, hunk)))?.pullRequestId ?? null);
}

/**
 * For each hunk of `entry`, the pull request it may fold under as a repeat, or `null`. A hunk with any
 * finding of its own, decided or not, never folds, so a decision cannot fold a hunk away (REQ-026 AC11).
 */
export function foldableRepeats(group: TicketGroup, entry: BoardEntry): (number | null)[] {
  return repeats(group, entry).map((from, index) => (from !== null && !entry.findings.some((f) => f.hunkIndex === index) ? from : null));
}

/** One run's line in a ticket's comparison. */
export interface RunSummary {
  pullRequestId: number;
  promptVersion: string | null;
  openFindings: number;
  hunks: number;
  /** Hunks with the same file and diff as a run shown above it. */
  same: number;
}

/** What the reviewer compares across the runs of one ticket. */
export function compareRuns(group: TicketGroup): RunSummary[] {
  return group.entries.map((entry) => ({
    pullRequestId: entry.pullRequestId,
    promptVersion: entry.promptVersion,
    openFindings: entry.findings.filter((f) => f.status === 'Open').length,
    hunks: entry.review?.hunks.length ?? 0,
    same: repeats(group, entry).filter((r) => r !== null).length
  }));
}

/** The file name and its folder (with the trailing slash), for a two-line file list. */
export function splitPath(path: string): { name: string; folder: string } {
  const cut = path.lastIndexOf('/');
  return cut < 0 ? { name: path, folder: '' } : { name: path.slice(cut + 1), folder: path.slice(0, cut + 1) };
}

/** One folder of the file tree with its files, in the order they are shown (REQ-026 AC4, ADR-0083). */
export interface FolderGroup<T extends { path: string }> {
  /** The folder with its trailing slash, or `''` for files at the repository's root. */
  folder: string;
  files: T[];
}

/**
 * Groups files by folder: each folder stands where its first file stood, so with files in risk order the
 * folders come in the order of their riskiest file, and the files of a folder keep their order.
 */
export function folderTree<T extends { path: string }>(files: T[]): FolderGroup<T>[] {
  const groups: FolderGroup<T>[] = [];
  const byFolder = new Map<string, FolderGroup<T>>();
  for (const file of files) {
    const { folder } = splitPath(file.path);
    let group = byFolder.get(folder);
    if (!group) {
      group = { folder, files: [] };
      byFolder.set(folder, group);
      groups.push(group);
    }

    group.files.push(file);
  }

  return groups;
}
