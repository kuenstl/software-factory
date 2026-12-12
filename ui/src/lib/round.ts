// A grilling round as tabs (REQ-002 AC16, ADR-0074): what each question's tab shows, and where to go next.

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
