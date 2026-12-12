// A grilling round as tabs (REQ-002 AC16, ADR-0074, ADR-k2d5): what each question's tab shows, and where to go next.

/**
 * What the developer picked for a question: the recommendation, one of its alternatives by position
 * (ADR-k2d5), an answer of their own, or leave it open.
 */
export type Choice = 'yes' | `alt-${number}` | 'other' | 'open';

/** The alternative a choice picks, by its position; null for any other choice. */
export function alternativeOf(choice: Choice | undefined): number | null {
  return choice?.startsWith('alt-') ? Number(choice.slice(4)) : null;
}

/** A question's answers in the order the round offers them: the recommendation, its alternatives, Something else, Leave open. */
export function offeredChoices(hasRecommendation: boolean, alternatives: number): Choice[] {
  return [
    ...(hasRecommendation ? (['yes'] as Choice[]) : []),
    ...Array.from({ length: alternatives }, (_, n) => `alt-${n}` as Choice),
    'other',
    'open'
  ];
}

/** Two answers are the same apart from case, spaces and a final full stop, as the orchestrator reads them (ADR-k2d5). */
export function sameAnswer(a: string, b: string): boolean {
  const plain = (text: string) => text.trim().replace(/\.$/, '').trim().toLowerCase();
  return plain(a) === plain(b);
}

/** A question's state as its tab shows it: answered, left open, or nothing usable chosen yet. */
export type QuestionState = 'answered' | 'open' | 'none';

/** The state of one question; Something else counts only once it has text. */
export function questionState(choice: Choice | undefined, other: string | undefined): QuestionState {
  if (choice === 'yes' || alternativeOf(choice) !== null || (choice === 'other' && (other ?? '').trim() !== '')) {
    return 'answered';
  }

  return choice === 'open' ? 'open' : 'none';
}

/**
 * The question to show after question `from` got a choice: the next one without a choice, wrapping
 * around; `from` itself when every other question has one.
 */
export function nextUnanswered(choices: Record<number, Choice>, count: number, from: number): number {
  for (let step = 1; step < count; step++) {
    const i = (from + step) % count;
    if (choices[i] === undefined) {
      return i;
    }
  }

  return from;
}

/**
 * The round's choices as the numbered lines the API reads; questions left open are left out (REQ-002 AC17).
 * An alternative is sent as its own answer, which the orchestrator recognises (ADR-k2d5).
 */
export function roundAnswer(
  questions: { alternatives: { answer: string }[] }[],
  choices: Record<number, Choice>,
  others: Record<number, string>
): string {
  return questions
    .map((q, i) => {
      const alternative = alternativeOf(choices[i]);
      if (alternative !== null) {
        return `${i + 1}. ${q.alternatives[alternative]?.answer ?? ''}`;
      }

      return choices[i] === 'yes' ? `${i + 1}. yes` : choices[i] === 'other' ? `${i + 1}. ${(others[i] ?? '').trim()}` : '';
    })
    .filter((line) => line !== '' && !/^\d+\. $/.test(line))
    .join('\n');
}

/** The tab to focus for a key in the tab row (ARIA tabs pattern), or null for a key that does not move. */
export function tabFor(key: string, current: number, count: number): number | null {
  switch (key) {
    case 'ArrowRight':
      return (current + 1) % count;
    case 'ArrowLeft':
      return (current - 1 + count) % count;
    case 'Home':
      return 0;
    case 'End':
      return count - 1;
    default:
      return null;
  }
}

/** A question of an earlier round, read back from the agent's turn; the answers of its alternatives (ADR-k2d5). */
export type AskedQuestion = { title: string; recommendation: string; alternatives: string[] };

/** One line of a sent round as the thread shows it: the question's title and what was picked. */
export type RoundPick = { title: string; picked: 'recommendation' | 'alternative' | 'own' | 'open'; text: string };

/**
 * The questions of a round turn ("1. Title: question", "   Recommended: …" under a first line),
 * or null when the turn is no round (REQ-002 AC16, ADR-0077).
 */
export function askedQuestions(text: string): AskedQuestion[] | null {
  const questions: AskedQuestion[] = [];
  for (const line of text.split('\n').slice(1)) {
    const asked = /^(\d+)\. ([^:]+): /.exec(line);
    const recommended = /^\s+Recommended: (.*)$/.exec(line);
    const alternative = /^\s+Or: (.*?)(?: — .*)?$/.exec(line);
    if (asked && Number(asked[1]) === questions.length + 1) {
      questions.push({ title: asked[2].trim(), recommendation: '', alternatives: [] });
    } else if (recommended && questions.length > 0) {
      questions[questions.length - 1].recommendation = recommended[1].trim();
    } else if (alternative && questions.length > 0) {
      questions[questions.length - 1].alternatives.push(alternative[1].trim());
    }
  }

  return questions.length > 0 ? questions : null;
}

/**
 * A sent round answer ("1. yes", "2. my words") read against its questions, one pick per question;
 * a question without a line was left open. Null when the answer has no numbered line (ADR-0077).
 */
export function roundPicks(answer: string, questions: AskedQuestion[]): RoundPick[] | null {
  const lines = new Map<number, string>();
  for (const line of answer.split('\n')) {
    const numbered = /^\s*(\d+)\.\s*(.*)$/.exec(line);
    if (numbered) {
      lines.set(Number(numbered[1]), numbered[2].trim());
    }
  }

  if (lines.size === 0) {
    return null;
  }

  return questions.map((q, i) => {
    const text = lines.get(i + 1);
    if (text === undefined || text === '') {
      return { title: q.title, picked: 'open', text: '' };
    }

    if (/^yes\.?$/i.test(text)) {
      return { title: q.title, picked: 'recommendation', text: q.recommendation };
    }

    const alternative = q.alternatives.find((a) => sameAnswer(a, text));
    return alternative === undefined ? { title: q.title, picked: 'own', text } : { title: q.title, picked: 'alternative', text: alternative };
  });
}
