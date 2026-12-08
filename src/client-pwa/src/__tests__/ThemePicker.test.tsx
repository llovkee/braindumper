import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from '../App';
import { THEMES } from '../hooks/useTheme';
import type { ApiClient } from '../services/apiClient';
import { OfflineDumpQueue } from '../services/offlineQueue';
import type { SurfaceResponse, UserProfileDto } from '../types/api';

const FORBIDDEN_PHRASES = [
  'tryb ochrony poznawczej',
  'bez poczucia winy',
  'wyrzuć wszystko',
  'co teraz zaprząta',
  'spróbuj najpierw',
  'nic ważnego nie dzieje się',
  'to zadanie wracało',
  'dlaczego teraz',
  '—',
  '–',
] as const;

function createMockApi(): ApiClient {
  const surface: SurfaceResponse = {
    effectiveEnergy: 'Medium',
    focusMode: 'LightTasks',
    generatedAt: '2026-12-08T17:00:00Z',
    focusItems: [],
    dueReviews: [],
  };

  const profile: UserProfileDto = {
    currentState: {
      energyLevel: 'Medium',
      overloadScore: 0.2,
      focusMode: 'LightTasks',
      source: 'Inferred',
      isOverwhelmed: false,
      updatedAt: '2026-12-08T17:00:00Z',
    },
    explicitRules: [],
    inferredTraits: [],
    autonomyPolicies: [
      {
        actionType: 'CreateCalendarEvent',
        level: 'RequireApproval',
        approvalCount: 6,
        rejectionCount: 0,
        suggestedUpgradeAvailable: true,
        updatedAt: '2026-12-08T17:00:00Z',
      },
    ],
  };

  return {
    createDump: vi.fn(),
    getDumpStatus: vi.fn(),
    getSurface: vi.fn(async () => surface),
    completeAtom: vi.fn(),
    deferAtom: vi.fn(),
    archiveAtom: vi.fn(),
    reviewAtom: vi.fn(),
    getActions: vi.fn(async () => []),
    approveAction: vi.fn(),
    rejectAction: vi.fn(),
    getAutonomyPolicies: vi.fn(async () => profile.autonomyPolicies),
    updateAutonomyPolicy: vi.fn(),
    getProfile: vi.fn(async () => profile),
    updateCognitiveState: vi.fn(),
    updateTraitOverride: vi.fn(),
    setAdaptationRuleEnabled: vi.fn(),
    rollbackAdaptationRule: vi.fn(),
    searchVault: vi.fn(async () => ({ query: '', hits: [] })),
    getVaultNote: vi.fn(),
    getVaultGraph: vi.fn(async () => ({ nodes: [], edges: [] })),
    subscribePush: vi.fn(),
  };
}

function createMemoryStorage(): Storage {
  const store = new Map<string, string>();
  return {
    get length() {
      return store.size;
    },
    clear() {
      store.clear();
    },
    getItem(key: string) {
      return store.get(key) ?? null;
    },
    key(index: number) {
      return Array.from(store.keys())[index] ?? null;
    },
    removeItem(key: string) {
      store.delete(key);
    },
    setItem(key: string, value: string) {
      store.set(key, value);
    },
  };
}

describe('ThemePicker and App shell', () => {
  beforeEach(() => {
    Object.defineProperty(window, 'localStorage', {
      value: createMemoryStorage(),
      configurable: true,
      writable: true,
    });
    delete document.documentElement.dataset.theme;
    let meta = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]');
    if (!meta) {
      meta = document.createElement('meta');
      meta.name = 'theme-color';
      document.head.appendChild(meta);
    }
    meta.content = '#1e1e1e';
  });

  it('switches across all 6 themes and updates dataset.theme and theme-color meta', async () => {
    const user = userEvent.setup();
    const api = createMockApi();
    const queue = new OfflineDumpQueue({ forceMemoryStorage: true });

    render(<App api={api} queue={queue} enableSse={false} />);

    for (const def of THEMES) {
      const btn = screen.getByRole('button', { name: def.label });
      await user.click(btn);

      expect(document.documentElement.dataset.theme).toBe(def.id);
      expect(window.localStorage.getItem('braindumper-theme')).toBe(def.id);
      expect(btn).toHaveAttribute('aria-pressed', 'true');
      expect(document.querySelector<HTMLMetaElement>('meta[name="theme-color"]')?.content).toBe(
        def.themeColor,
      );
    }
  });

  it('migrates legacy light/dark localStorage values to obsidian themes', async () => {
    const api = createMockApi();
    const queue = new OfflineDumpQueue({ forceMemoryStorage: true });

    window.localStorage.setItem('braindumper-theme', 'dark');
    const { unmount } = render(<App api={api} queue={queue} enableSse={false} />);
    await waitFor(() => {
      expect(document.documentElement.dataset.theme).toBe('obsidian-dark');
    });
    unmount();

    window.localStorage.setItem('braindumper-theme', 'light');
    render(<App api={api} queue={queue} enableSse={false} />);
    await waitFor(() => {
      expect(document.documentElement.dataset.theme).toBe('obsidian-light');
    });
  });

  it('renders all 4 views with telegraphic labels and zero lecturing phrases', async () => {
    const user = userEvent.setup();
    const api = createMockApi();
    const queue = new OfflineDumpQueue({ forceMemoryStorage: true });

    const { container } = render(<App api={api} queue={queue} enableSse={false} />);

    const assertNoLectures = () => {
      const text = container.textContent?.toLowerCase() ?? '';
      for (const phrase of FORBIDDEN_PHRASES) {
        expect(text).not.toContain(phrase);
      }
    };

    assertNoLectures();

    await user.click(screen.getAllByRole('button', { name: 'Teraz' })[0]!);
    await waitFor(() => expect(screen.getByText('Brak zadań')).toBeInTheDocument());
    assertNoLectures();

    await user.click(screen.getAllByRole('button', { name: 'Akcje' })[0]!);
    await waitFor(() => expect(screen.getByText('Brak propozycji')).toBeInTheDocument());
    expect(screen.getByText('5+ zatwierdzeń')).toBeInTheDocument();
    assertNoLectures();

    await user.click(screen.getAllByRole('button', { name: 'Baza' })[0]!);
    await waitFor(() => expect(screen.getByPlaceholderText('Szukaj...')).toBeInTheDocument());
    expect(screen.getByRole('tab', { name: 'Notatki' })).toHaveAttribute('aria-selected', 'true');
    assertNoLectures();
  });
});
