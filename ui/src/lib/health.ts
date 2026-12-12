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
