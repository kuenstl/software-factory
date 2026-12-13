import { describe, expect, it } from 'vitest';
import { countTrajectory, groupTrajectory, pathSegments, readEntry, toolGroupTitle } from './trajectory';

const tool = (name: string, extra: Record<string, unknown> = {}) => JSON.stringify({ kind: 'tool', tool: name, command: null, path: null, allowed: true, reason: null, ...extra });

describe('trajectory', () => {
  it('readEntry_WhenTheLineIsAnAssistantMessage_ShouldReadItAsAMessage', () => {
    expect(readEntry('{"seq":1,"kind":"assistant","text":"Reading **the** code"}')).toEqual({ kind: 'message', text: 'Reading **the** code' });
  });

  it('readEntry_WhenTheLineIsAToolRequest_ShouldReadTheCall', () => {
    expect(readEntry(tool('bash', { command: 'dotnet test', allowed: false, reason: 'no network' }))).toEqual({
      kind: 'tool',
      call: { tool: 'bash', command: 'dotnet test', path: null, pattern: null, allowed: false, reason: 'no network' }
    });
  });

  it('readEntry_WhenTheLineIsASearch_ShouldReadItsPatternAndFolder', () => {
    expect(readEntry(tool('Glob', { path: '.', pattern: '**/*.cs' }))).toEqual({
      kind: 'tool',
      call: { tool: 'Glob', command: null, path: '.', pattern: '**/*.cs', allowed: true, reason: null }
    });
  });

  it('pathSegments_WhenThePathHasFolders_ShouldKeepEachFolderWithItsSlash', () => {
    expect(pathSegments('/home/a/run-9/.factory/task.md')).toEqual(['/', 'home/', 'a/', 'run-9/', '.factory/', 'task.md']);
    expect(pathSegments('src/A.cs')).toEqual(['src/', 'A.cs']);
    expect(pathSegments('README.md')).toEqual(['README.md']);
    expect(pathSegments('src/Folder/')).toEqual(['src/', 'Folder/']);
    expect(pathSegments('.')).toEqual(['.']);
  });

  it('readEntry_WhenTheLineIsAnErrorStopUsageOrNote_ShouldReadItsKind', () => {
    expect(readEntry('{"kind":"error","text":"not logged in"}')).toEqual({ kind: 'error', text: 'not logged in' });
    expect(readEntry('{"kind":"stopped","text":"40 model calls"}')).toEqual({ kind: 'stopped', text: '40 model calls' });
    expect(readEntry('{"kind":"usage","total":1200}')).toEqual({ kind: 'usage', total: 1200 });
    expect(readEntry('{"kind":"cli","text":"started"}')).toEqual({ kind: 'note', label: 'cli', text: 'started' });
    expect(readEntry('{"seq":1,"source":"orchestrator","step":"Queued build 12"}')).toEqual({ kind: 'note', label: 'factory', text: 'Queued build 12' });
  });

  it('readEntry_WhenTheLineIsNotAKnownShape_ShouldKeepItRaw', () => {
    expect(readEntry('plain text')).toEqual({ kind: 'raw', text: 'plain text' });
    expect(readEntry('{"type":"tool"}')).toEqual({ kind: 'raw', text: '{"type":"tool"}' });
    expect(readEntry('[1]')).toEqual({ kind: 'raw', text: '[1]' });
  });

  it('groupTrajectory_WhenToolCallsFollowEachOther_ShouldFoldThemIntoOneGroupBetweenMessages', () => {
    const items = groupTrajectory(
      [
        '{"kind":"assistant","text":"First"}',
        '{"kind":"tool-start","text":"bash"}',
        tool('bash', { command: 'ls' }),
        '{"kind":"usage","total":500}',
        tool('edit', { path: 'src/A.cs', allowed: false }),
        '{"kind":"assistant","text":"Second"}'
      ].map(readEntry)
    );

    expect(items.map((i) => i.kind)).toEqual(['entry', 'tools', 'entry']);
    const group = items[1];
    expect(group.kind === 'tools' && group.calls.map((c) => c.tool)).toEqual(['bash', 'edit']);
    expect(group.kind === 'tools' && group.denied).toBe(1);
    expect(group.kind === 'tools' && toolGroupTitle(group)).toBe('2 tool calls: bash, edit · 1 denied · 500 tokens so far');
  });

  it('groupTrajectory_WhenAToolStartHasNoCall_ShouldStillShowTheTool', () => {
    const items = groupTrajectory(['{"kind":"tool-start","text":"view"}', '{"kind":"error","text":"boom"}'].map(readEntry));
    expect(items[0].kind === 'tools' && items[0].calls.map((c) => c.tool)).toEqual(['view']);
    expect(items[1]).toEqual({ kind: 'entry', entry: { kind: 'error', text: 'boom' } });
  });

  it('toolGroupTitle_WhenAToolRepeats_ShouldCountIt', () => {
    const [group] = groupTrajectory([tool('bash'), tool('bash'), tool('view')].map(readEntry));
    expect(group.kind === 'tools' && toolGroupTitle(group)).toBe('3 tool calls: bash ×2, view');
  });

  it('countTrajectory_WhenItHasMessagesCallsAndErrors_ShouldCountEach', () => {
    const items = groupTrajectory(['{"kind":"assistant","text":"a"}', tool('bash', { allowed: false }), tool('view'), '{"kind":"error","text":"x"}'].map(readEntry));
    expect(countTrajectory(items)).toEqual({ messages: 1, toolCalls: 2, denied: 1, errors: 1 });
  });
});
