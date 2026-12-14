import { describe, expect, it } from 'vitest';
import { applyTheme, loadTheme, nextTheme, saveTheme, THEME_KEY } from './theme';

function memoryStore() {
  const memory = new Map<string, string>();
  return { getItem: (k: string) => memory.get(k) ?? null, setItem: (k: string, v: string) => void memory.set(k, v) };
}

function fakeRoot() {
  const attributes = new Map<string, string>();
  return {
    attributes,
    setAttribute: (name: string, value: string) => void attributes.set(name, value),
    removeAttribute: (name: string) => void attributes.delete(name)
  };
}

describe('loadTheme', () => {
  it('loadTheme_WhenNothingIsSaved_ShouldFollowTheSystem', () => {
    expect(loadTheme(memoryStore())).toBe('system');
  });

  it('loadTheme_WhenAThemeWasSaved_ShouldReturnIt', () => {
    const store = memoryStore();
    saveTheme(store, 'dark');
    expect(loadTheme(store)).toBe('dark');
    saveTheme(store, 'light');
    expect(loadTheme(store)).toBe('light');
  });

  it('loadTheme_WhenTheSavedValueIsUnknown_ShouldFollowTheSystem', () => {
    const store = memoryStore();
    store.setItem(THEME_KEY, 'sepia');
    expect(loadTheme(store)).toBe('system');
  });
});

describe('applyTheme', () => {
  it('applyTheme_WhenDarkOrLight_ShouldSetDataTheme', () => {
    const root = fakeRoot();
    applyTheme(root, 'dark');
    expect(root.attributes.get('data-theme')).toBe('dark');
    applyTheme(root, 'light');
    expect(root.attributes.get('data-theme')).toBe('light');
  });

  it('applyTheme_WhenSystem_ShouldRemoveDataTheme', () => {
    const root = fakeRoot();
    applyTheme(root, 'dark');
    applyTheme(root, 'system');
    expect(root.attributes.has('data-theme')).toBe(false);
  });
});

describe('nextTheme', () => {
  it('nextTheme_WhenPressedThreeTimes_ShouldGoThroughLightAndDarkBackToSystem', () => {
    expect(nextTheme('system')).toBe('light');
    expect(nextTheme('light')).toBe('dark');
    expect(nextTheme('dark')).toBe('system');
  });
});
