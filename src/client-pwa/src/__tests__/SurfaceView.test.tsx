import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { ApiClient } from '../services/apiClient';
import type { AtomActionResponse, SurfacedItemDto, SurfaceResponse } from '../types/api';
import { SurfaceView } from '../views/SurfaceView';

function buildFocusItem(id: string, title: string, microStep: string | null): SurfacedItemDto {
  return {
    atom: {
      id,
      sourceDumpId: 'dump-1',
      kind: 'Task',
      title,
      normalizedContent: `Pełna treść zadania ${title}.`,
      tags: ['dom'],
      metadata: {
        emotionalValence: -0.6,
        arousal: 0.8,
        activationFriction: 'High',
        requiredEnergy: 'Low',
        urgency: 'Deadline',
        dueAt: '2026-12-01T10:00:00Z',
        microStep,
        mnemonicCue: null,
        isOverwhelmSignal: true,
      },
      lifecycleState: 'Active',
      deferCount: 3,
      hasChronicAvoidanceSignal: true,
      spacedRepetition: null,
      vaultLocation: {
        relativePath: `tasks/${id}.md`,
        anchorId: null,
        contentHash: 'abc',
      },
      createdAt: '2026-12-01T09:00:00Z',
      updatedAt: '2026-12-08T10:00:00Z',
    },
    score: 0.92,
    reason: 'Niski próg',
    showMicroStepOnly: true,
    suggestGuiltFreeRelease: true,
  };
}

function createSurfaceResponse(energy: SurfaceResponse['effectiveEnergy']): SurfaceResponse {
  return {
    effectiveEnergy: energy,
    focusMode: energy === 'Overwhelmed' ? 'Recovery' : 'LightTasks',
    generatedAt: '2026-12-08T17:00:00Z',
    focusItems: [
      buildFocusItem('atom-1', 'Opłacić fakturę za prąd', 'Otwórz aplikację banku i wyszukaj odbiorcę.'),
      buildFocusItem('atom-2', 'Kupić mleko', 'Dopisz mleko na górze listy zakupów.'),
      buildFocusItem('atom-3', 'Posprzątać biurko', 'Odłóż jeden kubek do kuchni.'),
    ],
    dueReviews: [
      {
        atomId: 'rev-1',
        title: 'Przychód a dochód',
        normalizedContent: 'Przychód to cała sprzedaż, a dochód to przychód minus koszty.',
        mnemonicCue: 'PRZYchód PRZYchodzi cały; DOchód to to, co DOstajesz po kosztach.',
        spacedRepetition: {
          easeFactor: 2.5,
          intervalDays: 3,
          repetitions: 1,
          nextReviewAt: '2026-12-08T12:00:00Z',
          lastReviewedAt: '2026-12-05T12:00:00Z',
        },
        vaultRelativePath: 'knowledge/przychod-dochod.md',
      },
    ],
  };
}

function createMockApi(surfaceByEnergy: (energy?: string) => SurfaceResponse): ApiClient {
  const actionResult: AtomActionResponse = {
    atomId: 'atom-1',
    lifecycleState: 'Completed',
    deferCount: 0,
    hasChronicAvoidanceSignal: false,
    spacedRepetition: null,
    updatedAt: '2026-12-08T17:10:00Z',
  };

  return {
    createDump: vi.fn(),
    getDumpStatus: vi.fn(),
    getSurface: vi.fn(async (energy) => surfaceByEnergy(energy)),
    completeAtom: vi.fn(async () => actionResult),
    deferAtom: vi.fn(
      async (): Promise<AtomActionResponse> => ({
        ...actionResult,
        lifecycleState: 'Deferred',
        deferCount: 4,
      }),
    ),
    archiveAtom: vi.fn(
      async (): Promise<AtomActionResponse> => ({
        ...actionResult,
        lifecycleState: 'Archived',
      }),
    ),
    reviewAtom: vi.fn(async () => actionResult),
    getActions: vi.fn(),
    approveAction: vi.fn(),
    rejectAction: vi.fn(),
    getAutonomyPolicies: vi.fn(),
    updateAutonomyPolicy: vi.fn(),
    getProfile: vi.fn(),
    updateCognitiveState: vi.fn(),
    updateTraitOverride: vi.fn(),
    setAdaptationRuleEnabled: vi.fn(),
    rollbackAdaptationRule: vi.fn(),
    searchVault: vi.fn(),
    getVaultNote: vi.fn(),
    getVaultGraph: vi.fn(),
    subscribePush: vi.fn(),
  };
}

describe('SurfaceView', () => {
  it('limits to 2 microsteps in Overwhelmed mode with progressive disclosure and zero lecturing banners', async () => {
    const api = createMockApi(() => createSurfaceResponse('Overwhelmed'));

    const { container } = render(<SurfaceView api={api} />);

    await waitFor(() => {
      expect(screen.getByText('Opłacić fakturę za prąd')).toBeInTheDocument();
    });

    // At most 2 cards rendered in Overwhelmed mode even if backend returned 3
    expect(screen.getByText('Kupić mleko')).toBeInTheDocument();
    expect(screen.queryByText('Posprzątać biurko')).not.toBeInTheDocument();

    // Microstep visible, full content collapsed in <details>
    expect(
      screen.getByText('Otwórz aplikację banku i wyszukaj odbiorcę.'),
    ).toBeInTheDocument();
    const detailsElements = container.querySelectorAll('details');
    expect(detailsElements).toHaveLength(2);
    expect(detailsElements[0]).not.toHaveAttribute('open');
    expect(screen.getAllByText('Treść')).toHaveLength(2);
    expect(screen.getAllByText('Odłożono 3x')).toHaveLength(2);

    // Action buttons are single-word labels
    expect(screen.getAllByRole('button', { name: 'Zrobione' })).toHaveLength(2);
    expect(screen.getAllByRole('button', { name: 'Odłóż' })).toHaveLength(2);
    expect(screen.getAllByRole('button', { name: 'Archiwizuj' })).toHaveLength(2);

    // Zero psychological lectures or punitive markers
    const fullText = container.textContent?.toLowerCase() ?? '';
    expect(fullText).not.toContain('tryb ochrony poznawczej');
    expect(fullText).not.toContain('to zadanie wracało');
    expect(fullText).not.toContain('bez poczucia winy');
    expect(fullText).not.toContain('dlaczego teraz');
    expect(fullText).not.toContain('zaległ');
    expect(fullText).not.toContain('streak');
  });

  it('supports task actions and telegraphic SM-2 review flow in Medium mode', async () => {
    const user = userEvent.setup();
    const api = createMockApi(() => createSurfaceResponse('Medium'));

    const { container } = render(<SurfaceView api={api} />);

    await waitFor(() => {
      expect(screen.getByText('Przychód a dochód')).toBeInTheDocument();
    });

    expect(screen.getByText('Powtórki (1)')).toBeInTheDocument();
    expect(screen.getByText('3d')).toBeInTheDocument();
    expect(container.textContent?.toLowerCase()).not.toContain('spróbuj najpierw');

    const doneButtons = screen.getAllByRole('button', { name: 'Zrobione' });
    await user.click(doneButtons[0]!);
    expect(api.completeAtom).toHaveBeenCalledWith('atom-1');
    expect(screen.getByRole('status')).toHaveTextContent('Ukończono');

    await user.click(screen.getByRole('button', { name: 'Pokaż' }));
    expect(screen.getByText('Skojarzenie')).toBeInTheDocument();
    expect(screen.getByText(/PRZYchód PRZYchodzi cały/i)).toBeInTheDocument();
    expect(container.textContent?.toLowerCase()).not.toContain('jak łatwo było');

    await user.click(screen.getByRole('button', { name: '4 · Dobrze' }));
    expect(api.reviewAtom).toHaveBeenCalledWith('rev-1', { quality: 4 });
    expect(screen.getByRole('status')).toHaveTextContent('Zapisano ocenę');
  });

  it('fetches surface once on mount and follows backend Overwhelmed transition on refreshToken', async () => {
    let backendEnergy: SurfaceResponse['effectiveEnergy'] = 'Medium';
    const api = createMockApi((energy) =>
      createSurfaceResponse((energy as SurfaceResponse['effectiveEnergy']) ?? backendEnergy),
    );

    const { rerender } = render(<SurfaceView api={api} refreshToken={0} />);

    await waitFor(() => {
      expect(screen.getByText('Posprzątać biurko')).toBeInTheDocument();
    });

    expect(api.getSurface).toHaveBeenCalledTimes(1);
    expect(api.getSurface).toHaveBeenLastCalledWith(undefined);

    backendEnergy = 'Overwhelmed';
    rerender(<SurfaceView api={api} refreshToken={1} />);

    await waitFor(() => {
      expect(screen.queryByText('Posprzątać biurko')).not.toBeInTheDocument();
    });

    expect(api.getSurface).toHaveBeenCalledTimes(2);
    expect(api.getSurface).toHaveBeenLastCalledWith(undefined);
    expect(screen.queryByText(/tryb ochrony poznawczej/i)).not.toBeInTheDocument();
  });

  it('allows manual energy override and returning to Auto mode', async () => {
    const user = userEvent.setup();
    const api = createMockApi((energy) =>
      createSurfaceResponse((energy as SurfaceResponse['effectiveEnergy']) ?? 'Medium'),
    );

    render(<SurfaceView api={api} />);

    await waitFor(() => {
      expect(api.getSurface).toHaveBeenCalledTimes(1);
    });

    expect(screen.queryByRole('button', { name: 'Auto' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /niska/i }));
    await waitFor(() => {
      expect(api.getSurface).toHaveBeenLastCalledWith('Low');
    });

    await user.click(screen.getByRole('button', { name: 'Auto' }));
    await waitFor(() => {
      expect(api.getSurface).toHaveBeenLastCalledWith(undefined);
    });
  });
});
