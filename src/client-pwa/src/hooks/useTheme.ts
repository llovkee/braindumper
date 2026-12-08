import { useCallback, useEffect, useState } from 'react';

export type ThemeId =
  | 'obsidian-dark'
  | 'obsidian-light'
  | 'nord'
  | 'gruvbox'
  | 'catppuccin'
  | 'ink';

export interface ThemeDefinition {
  id: ThemeId;
  label: string;
  swatch: string;
  themeColor: string;
}

export const THEMES: readonly ThemeDefinition[] = [
  { id: 'obsidian-dark', label: 'Obsidian', swatch: '#8b7cf6', themeColor: '#1e1e1e' },
  { id: 'obsidian-light', label: 'Papier', swatch: '#6355d8', themeColor: '#fcfcfc' },
  { id: 'nord', label: 'Nord', swatch: '#88c0d0', themeColor: '#2e3440' },
  { id: 'gruvbox', label: 'Gruvbox', swatch: '#d79921', themeColor: '#282828' },
  { id: 'catppuccin', label: 'Mocha', swatch: '#b4befe', themeColor: '#1e1e2e' },
  { id: 'ink', label: 'Tusz', swatch: '#18181b', themeColor: '#ffffff' },
] as const;

const STORAGE_KEY = 'braindumper-theme';
const THEME_IDS = new Set<string>(THEMES.map((item) => item.id));

function migrateStoredTheme(saved: string | null): ThemeId | null {
  if (!saved) {
    return null;
  }
  if (saved === 'dark') {
    return 'obsidian-dark';
  }
  if (saved === 'light') {
    return 'obsidian-light';
  }
  if (THEME_IDS.has(saved)) {
    return saved as ThemeId;
  }
  return null;
}

function detectInitialTheme(): ThemeId {
  if (typeof window === 'undefined') {
    return 'obsidian-dark';
  }
  try {
    const migrated = migrateStoredTheme(window.localStorage.getItem(STORAGE_KEY));
    if (migrated) {
      return migrated;
    }
  } catch {
    // Ignore restricted storage access and fall back to media query.
  }
  if (typeof window.matchMedia === 'function') {
    return window.matchMedia('(prefers-color-scheme: dark)').matches
      ? 'obsidian-dark'
      : 'obsidian-light';
  }
  return 'obsidian-dark';
}

function updateThemeColorMeta(themeId: ThemeId): void {
  if (typeof document === 'undefined') {
    return;
  }
  const definition = THEMES.find((item) => item.id === themeId);
  if (!definition) {
    return;
  }
  const meta = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]');
  if (meta) {
    meta.content = definition.themeColor;
  }
}

export function useTheme(): { theme: ThemeId; setTheme: (id: ThemeId) => void } {
  const [theme, setThemeState] = useState<ThemeId>(detectInitialTheme);

  useEffect(() => {
    document.documentElement.dataset.theme = theme;
    updateThemeColorMeta(theme);
    try {
      window.localStorage.setItem(STORAGE_KEY, theme);
    } catch {
      // Safe no-op in storage-restricted contexts.
    }
  }, [theme]);

  const setTheme = useCallback((id: ThemeId) => {
    if (THEME_IDS.has(id)) {
      setThemeState(id);
    }
  }, []);

  return { theme, setTheme };
}
