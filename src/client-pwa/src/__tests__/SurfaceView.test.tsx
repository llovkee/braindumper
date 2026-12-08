import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { ApiClient } from '../services/apiClient';
import type { AtomActionResponse, SurfacedItemDto, SurfaceResponse } from '../types/api';
import { SurfaceView } from '../views/SurfaceView';

function buildFocusItem(id: string, title: string, microStep: string): SurfacedItemDto {
  return {
    atom: {
      id,
      sourceDumpId: 'dump-1',
      kind: 'Task',
      title,
      normalizedContent: `Pełny długi opis zadania ${title}, który nie powinien przytłaczać.`,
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
    reason: 'Niski próg wejścia dla stanu przeciążenia',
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
  it('shows protective banner and at most 2 microsteps in Overwhelmed mode without punitive red elements', async () => {
    const api = createMockApi(() => createSurfaceResponse('Overwhelmed'));

    const { container } = render(<SurfaceView api={api} />);

    await waitFor(() => {
      expect(screen.getByText(/tryb ochrony poznawczej/i)).toBeInTheDocument();
    });

    // At most 2 cards rendered in Overwhelmed mode even if backend returned 3
    expect(screen.getByText('Opłacić fakturę za prąd')).toBeInTheDocument();
    expect(screen.getByText('Kupić mleko')).toBeInTheDocument();
    expect(screen.queryByText('Posprzątać biurko')).not.toBeInTheDocument();

    // Microstep shown, full overwhelming description hidden
    expect(
      screen.getByText('Otwórz aplikację banku i wyszukaj odbiorcę.'),
    ).toBeInTheDocument();
    expect(
      screen.queryByText(/pełny długi opis zadania opłacić fakturę/i),
    ).not.toBeInTheDocument();

    // Zero punitive copy or red/danger/streak/overdue markers
    const fullText = container.textContent?.toLowerCase() ?? '';
    expect(fullText).not.toContain('zaległ');
    expect(fullText).not.toContain('seria dni');
    expect(fullText).not.toContain('streak');
    expect(container.querySelector('[class*="danger"], [class*="overdue"], [class*="red"]')).toBeNull();
  });

  it('supports gentle task actions and SM-2 spaced repetition review in Medium energy mode', async () => {
    const user = userEvent.setup();
    const api = createMockApi(() => createSurfaceResponse('Medium'));

    render(<SurfaceView api={api} />);

    await waitFor(() => {
      expect(screen.getByText('Przychód a dochód')).toBeInTheDocument();
    });

    // Complete first task
    const doneButtons = screen.getAllByRole('button', { name: 'Zrobione' });
    await user.click(doneButtons[0]!);
    expect(api.completeAtom).toHaveBeenCalledWith('atom-1');

    // Reveal mnemonic and rate SM-2 quality 4
    await user.click(screen.getByRole('button', { name: /pokaż mnemotechnikę/i }));
    expect(
      screen.getByText(/PRZYchód PRZYchodzi cały/i),
    ).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /4 · dobrze/i }));
    expect(api.reviewAtom).toHaveBeenCalledWith('rev-1', { quality: 4 });
  });

  it('fetches surface only once on mount and follows backend Overwhelmed transition on refreshToken', async () => {
    let backendEnergy: SurfaceResponse['effectiveEnergy'] = 'Medium';
    const api = createMockApi((energy) => createSurfaceResponse((energy as SurfaceResponse['effectiveEnergy']) ?? backendEnergy));

    const { rerender } = render(<SurfaceView api={api} refreshToken={0} />);

    await waitFor(() => {
      expect(screen.getByText('Posprzątać biurko')).toBeInTheDocument();
    });

    expect(api.getSurface).toHaveBeenCalledTimes(1);
    expect(api.getSurface).toHaveBeenLastCalledWith(undefined);
    expect(screen.queryByText(/tryb ochrony poznawczej/i)).not.toBeInTheDocument();

    backendEnergy = 'Overwhelmed';
    rerender(<SurfaceView api={api} refreshToken={1} />);

    await waitFor(() => {
      expect(screen.getByText(/tryb ochrony poznawczej/i)).toBeInTheDocument();
    });

    expect(api.getSurface).toHaveBeenCalledTimes(2);
    expect(api.getSurface).toHaveBeenLastCalledWith(undefined);
    expect(screen.queryByText('Posprzątać biurko')).not.toBeInTheDocument();
  });

  it('allows manual energy override and returning to automatic backend tracking', async () => {
    const user = userEvent.setup();
    const api = createMockApi((energy) =>
      createSurfaceResponse((energy as SurfaceResponse['effectiveEnergy']) ?? 'Medium'),
    );

    render(<SurfaceView api={api} />);

    await waitFor(() => {
      expect(api.getSurface).toHaveBeenCalledTimes(1);
    });

    await user.click(screen.getByRole('button', { name: /niska/i }));
    await waitFor(() => {
      expect(api.getSurface).toHaveBeenLastCalledWith('Low');
    });

    await user.click(screen.getByRole('button', { name: /wróć do trybu automatycznego/i }));
    await waitFor(() => {
      expect(api.getSurface).toHaveBeenLastCalledWith(undefined);
    });
  });
});
