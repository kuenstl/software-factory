// The plan page's text helpers (REQ-034 AC12, AC13): test checks as sentences, writing steps, risk.
import { inlineText, parseInline } from './markdown.ts';
import type { PlanWritingStep, RiskTier, RunStatus } from './types.ts';

/** A check that names a test: `TestClass: Method_WhenCondition_ShouldResult (inputs)`. */
export interface TestCheck {
  kind: 'test';
  /** `ThermostatTests` */
  testClass: string;
  /** `EffectiveTarget_WhenAtNight_ShouldBeThreeDegreesLower` */
  method: string;
  /** `Effective target when at night should be three degrees lower` */
  sentence: string;
  /** `['23:00', '05:59']` from `(23:00 and 05:59)` */
  inputs: string[];
}

/** Any other check, shown as the text it is. */
export interface TextCheck {
  kind: 'text';
  text: string;
}

const TEST_CHECK = /^([A-Za-z_][\w.]*)\s*:\s*([A-Za-z]\w*_\w+)\s*(?:\((.*)\))?\s*$/;

/** Reads a task's check as a test name with its inputs when it is one; otherwise as text. */
export function parseCheck(text: string): TestCheck | TextCheck {
  const trimmed = text.trim();
  const match = TEST_CHECK.exec(trimmed);
  if (!match) {
    return { kind: 'text', text: trimmed };
  }

  const [, testClass, method, inputs] = match;
  return {
    kind: 'test',
    testClass,
    method,
    sentence: testSentence(method),
    inputs: (inputs ?? '').split(/\s*,\s*|\s+and\s+/).map((i) => i.trim()).filter((i) => i.length > 0)
  };
}

/** `EffectiveTarget_WhenAtNight_ShouldBeThreeDegreesLower` → `Effective target when at night should be three degrees lower`. */
export function testSentence(method: string): string {
  const words = method
    .split('_')
    .flatMap((part) => part.match(/[A-Z]+(?=[A-Z][a-z])|[A-Z]?[a-z]+|[A-Z]+|\d+/g) ?? [])
    .map((word) => (word.length > 1 && word === word.toUpperCase() ? word : word.toLowerCase()));
  const sentence = words.join(' ');
  return sentence.charAt(0).toUpperCase() + sentence.slice(1);
}

/** The parts of a test's full name, each ending at a `.` or `_`, so the name can wrap there. */
export function nameParts(name: string): string[] {
  return name.match(/[^._]+[._]?|[._]/g) ?? [name];
}

/** A check on one line for a folded task (REQ-034 AC5): a test as its sentence, other text as its first line
 *  without Markdown marks: `Run \`dotnet test\`` → `Run dotnet test`. */
export function checkSummary(text: string): string {
  const check = parseCheck(text);
  if (check.kind === 'test') {
    return check.sentence;
  }

  const first = check.text.split('\n').map((l) => l.trim()).find((l) => l.length > 0) ?? '';
  return inlineText(parseInline(first.replace(/^(?:[-*+]|\d+[.)])\s+/, ''))).trim();
}

/** Plans longer than this show their tasks folded, each as its head and one line (REQ-034 AC5). */
export const FOLD_TASKS_ABOVE = 3;

/** Whether a task fails one of the five checks by itself, so it stays open in a folded plan. */
export function taskNeedsLook(task: { title: string; files: string[]; rules: number[]; check: string; size: string }, ruleCount: number): boolean {
  return (
    task.title.trim() === '' ||
    task.files.length === 0 ||
    task.rules.length === 0 ||
    task.rules.some((r) => r < 1 || r > ruleCount) ||
    task.check.trim() === '' ||
    task.size === 'L'
  );
}

/** What the agent does in a step, as the progress panel says it. */
export function stepText(step: PlanWritingStep): string {
  switch (step) {
    case 'Waiting':
      return 'Waiting for another plan to finish';
    case 'Research':
      return 'Researching the code';
    case 'Plan':
      return 'Planning the tasks';
  }
}

/** The two steps of a write, in order (REQ-034 AC1). */
export const WRITING_STEPS = ['Research', 'Plan'] as const satisfies readonly PlanWritingStep[];

/** Whether a step of the write is done while the write is at `current`. */
export function writingStepDone(current: PlanWritingStep, step: PlanWritingStep): boolean {
  return WRITING_STEPS.indexOf(step as (typeof WRITING_STEPS)[number]) < WRITING_STEPS.indexOf(current as (typeof WRITING_STEPS)[number]);
}

/** Time since a write started: `0 s`, `45 s`, `1 min 05 s`, `12 min 30 s`. */
export function elapsedText(ms: number): string {
  const seconds = Math.max(0, Math.floor(ms / 1000));
  if (seconds < 60) {
    return `${seconds} s`;
  }

  return `${Math.floor(seconds / 60)} min ${String(seconds % 60).padStart(2, '0')} s`;
}

const TIERS: readonly RiskTier[] = ['Low', 'Medium', 'High'];

/** The highest risk tier of the tasks; null without tasks or tiers. */
export function highestRisk(tasks: { risk?: RiskTier }[]): RiskTier | null {
  return tasks.reduce<RiskTier | null>((highest, t) => (t.risk && (highest === null || TIERS.indexOf(t.risk) > TIERS.indexOf(highest)) ? t.risk : highest), null);
}

/** The file name of a repository path: `src/Acme/Thermostat.cs` → `Thermostat.cs`. */
export function fileName(path: string): string {
  return path.split('/').at(-1) ?? path;
}

/**
 * What withdrawing a plan's approval does, said before a person does it (REQ-034 AC18, ADR-ky3x): the plan becomes
 * a draft again; a run waiting to start is cancelled; sub-issues already written stay. A running run refuses it.
 */
export function withdrawText(run: { id: number; status: RunStatus } | null, writtenSubIssues: number, subTaskWord: string, tracker: string): string {
  if (run?.status === 'Running') {
    return `Run ${run.id} is running; the approval can be withdrawn once it has ended.`;
  }

  const parts = ['To change the plan or answer a new open question, withdraw the approval: the plan becomes a draft again'];
  if (run?.status === 'Planned') {
    parts.push(`run ${run.id}, which has not started, is cancelled`);
  }

  if (writtenSubIssues > 0) {
    parts.push(`the ${writtenSubIssues === 1 ? subTaskWord : `${writtenSubIssues} ${subTaskWord}s`} in ${tracker} stay${writtenSubIssues === 1 ? 's' : ''} as ${writtenSubIssues === 1 ? 'it is' : 'they are'}`);
  }

  return `${parts.join('; ')}.`;
}
