// The colour theme the user chose (REQ-020 AC9). "System" follows the operating system
// (`prefers-color-scheme`); "Light" and "Dark" set `data-theme` on <html>, which app.css reads.
// The choice is kept in the browser; app.html applies it before the first paint, so a page
// never flashes the other theme.

import type { KeyValueStore } from './review-marks.ts';

export type Theme = 'system' | 'light' | 'dark';

/** How the theme button names each theme. */
export const themeLabels: Readonly<Record<Theme, string>> = { system: 'System', light: 'Light', dark: 'Dark' };

/** The theme one press of the theme button moves to: System, then Light, then Dark, then System again. */
export function nextTheme(theme: Theme): Theme {
  return theme === 'system' ? 'light' : theme === 'light' ? 'dark' : 'system';
}

/** Where the choice is kept; app.html reads the same key. */
export const THEME_KEY = 'factory.theme';

/** The saved choice; anything else (nothing saved, an old value) is "System". */
export function loadTheme(store: KeyValueStore): Theme {
  const saved = store.getItem(THEME_KEY);
  return saved === 'light' || saved === 'dark' ? saved : 'system';
}

export function saveTheme(store: KeyValueStore, theme: Theme): void {
  store.setItem(THEME_KEY, theme);
}

/** Sets the page's theme: `data-theme` for Light or Dark, none for System. */
export function applyTheme(root: Pick<HTMLElement, 'setAttribute' | 'removeAttribute'>, theme: Theme): void {
  if (theme === 'system') {
    root.removeAttribute('data-theme');
  } else {
    root.setAttribute('data-theme', theme);
  }
}
