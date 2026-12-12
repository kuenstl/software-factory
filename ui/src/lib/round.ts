// A grilling round as tabs (REQ-002 AC16, ADR-0072): what each question's tab shows, and where to go next.

/** What the developer picked for a question: the recommendation, an answer of their own, or leave it open. */
export type Choice = 'yes' | 'other' | 'open';

/** A question's state as its tab shows it: answered, left open, or nothing usable chosen yet. */
export type QuestionState = 'answered' | 'open' | 'none';

/** The state of one question; Something else counts only once it has text. */
export function questionState(choice: Choice | undefined, other: string | undefined): QuestionState {
  if (choice === 'yes' || (choice === 'other' && (other ?? '').trim() !== '')) {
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

/** The round's choices as the numbered lines the API reads; questions left open are left out (REQ-002 AC17). */
export function roundAnswer(count: number, choices: Record<number, Choice>, others: Record<number, string>): string {
  return Array.from({ length: count }, (_, i) =>
    choices[i] === 'yes' ? `${i + 1}. yes` : choices[i] === 'other' ? `${i + 1}. ${(others[i] ?? '').trim()}` : ''
  )
    .filter((line) => line !== '')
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

/** A question of an earlier round, read back from the agent's turn. */
export type AskedQuestion = { title: string; recommendation: string };

/** One line of a sent round as the thread shows it: the question's title and what was picked. */
export type RoundPick = { title: string; picked: 'recommendation' | 'own' | 'open'; text: string };

/**
 * The questions of a round turn ("1. Title: question", "   Recommended: …" under a first line),
 * or null when the turn is no round (REQ-002 AC16, ADR-0074).
 */
export function askedQuestions(text: string): AskedQuestion[] | null {
  const questions: AskedQuestion[] = [];
  for (const line of text.split('\n').slice(1)) {
    const asked = /^(\d+)\. ([^:]+): /.exec(line);
    const recommended = /^\s+Recommended: (.*)$/.exec(line);
    if (asked && Number(asked[1]) === questions.length + 1) {
      questions.push({ title: asked[2].trim(), recommendation: '' });
    } else if (recommended && questions.length > 0) {
      questions[questions.length - 1].recommendation = recommended[1].trim();
    }
  }

  return questions.length > 0 ? questions : null;
}

/**
 * A sent round answer ("1. yes", "2. my words") read against its questions, one pick per question;
 * a question without a line was left open. Null when the answer has no numbered line (ADR-0074).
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

    return /^yes\.?$/i.test(text) ? { title: q.title, picked: 'recommendation', text: q.recommendation } : { title: q.title, picked: 'own', text };
  });
}
