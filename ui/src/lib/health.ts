// The health page's words for tokens, budgets and connectivity checks (REQ-008).
import type { RunBudget, Token } from './types';

/** The state word of a token; every state also has a dot (DESIGN.md: never colour alone). */
export function tokenStateText(token: Token): string {
  switch (token.state) {
    case 'Missing':
      return 'Not stored';
    case 'Expired':
      return 'Expired';
    case 'ExpiresSoon':
      return token.daysLeft === 0 ? 'Expires today' : token.daysLeft === 1 ? 'Expires tomorrow' : `Expires in ${token.daysLeft} days`;
    case 'Valid':
      return 'Valid';
    default:
      return token.stored ? 'Expiry not recorded' : 'Not stored (optional)';
  }
}

/** The dot of a token's state: filled when valid, bad when someone must act, hollow when unknown. */
export function tokenStateClass(token: Token): string {
  switch (token.state) {
    case 'Valid':
      return 'filled';
    case 'Missing':
    case 'Expired':
    case 'ExpiresSoon':
      return 'bad';
    default:
      return '';
  }
}

/** Whether a token needs replacing: it is missing, expired or expires soon. */
export function tokenNeedsReplacing(token: Token): boolean {
  return token.state === 'Missing' || token.state === 'Expired' || token.state === 'ExpiresSoon';
}

/** Whether any token needs renewing or storing: the page then says how. */
export function tokensNeedAction(tokens: Token[]): boolean {
  return tokens.some((t) => t.state !== 'Valid');
}

/** "400,000" or "No limit". */
export function limit(value: number | null): string {
  return value === null ? 'No limit' : value.toLocaleString('en-US');
}

/** "40 min", "2 h", "1 h 30 min". */
export function minutes(total: RunBudget['timeoutMinutes']): string {
  const hours = Math.floor(total / 60);
  const rest = total % 60;
  if (hours === 0) {
    return `${rest} min`;
  }

  return rest === 0 ? `${hours} h` : `${hours} h ${rest} min`;
}

/** Whether the budgets table needs a token column: only when a budget sets `maxTokens` (ADR-2ksp). */
export function showsTokens(budgets: RunBudget[]): boolean {
  return budgets.some((b) => b.maxTokens !== null);
}

/** A git commit id cut to 7 characters, the way git shows it, keeping a suffix such as `-dirty`; anything else as it is. */
export function shortCommit(commit: string | null): string | null {
  const match = commit === null ? null : /^([0-9a-f]{7})[0-9a-f]{33}(-.+)?$/.exec(commit);
  return match ? match[1] + (match[2] ?? '') : commit;
}
