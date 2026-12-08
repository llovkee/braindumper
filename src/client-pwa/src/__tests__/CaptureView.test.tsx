import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { ApiClient } from '../services/apiClient';
import { OfflineDumpQueue } from '../services/offlineQueue';
import type { CreateDumpResponse } from '../types/api';
import { CaptureView } from '../views/CaptureView';

function createMockApi(overrides: Partial<ApiClient> = {}): ApiClient {
  return {
    createDump: vi.fn(async (req): Promise<CreateDumpResponse> => ({
      dumpId: 'dump-123',
      clientGeneratedId: req.clientGeneratedId ?? null,
      status: 'Queued',
      capturedAt: req.capturedAt ?? '2026-12-08T17:00:00Z',
      isDuplicate: false,
    })),
    getDumpStatus: vi.fn(),
    getSurface: vi.fn(),
    completeAtom: vi.fn(),
    deferAtom: vi.fn(),
    archiveAtom: vi.fn(),
    reviewAtom: vi.fn(),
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
    ...overrides,
  };
}

describe('CaptureView', () => {
  it('submits dump with energy chip and telegraphic confirmation without instructional copy', async () => {
    const user = userEvent.setup();
    const api = createMockApi();
    const queue = new OfflineDumpQueue({ forceMemoryStorage: true });
    const onCaptured = vi.fn();

    const { container } = render(
      <CaptureView api={api} queue={queue} isOnline onCaptured={onCaptured} />,
    );

    const textarea = screen.getByLabelText('Nowa myśl');
    expect(textarea).toHaveFocus();
    expect(textarea).toHaveAttribute('placeholder', 'Nowa myśl...');

    const text = container.textContent?.toLowerCase() ?? '';
    expect(text).not.toContain('wyrzuć wszystko');
    expect(text).not.toContain('co teraz zaprząta');
    expect(text).not.toContain('opcjonalnie');

    await user.type(textarea, 'Znowu odkładam fakturę za prąd i kup mleko');
    await user.click(screen.getByRole('button', { name: /przeciążenie/i }));
    await user.click(screen.getByRole('button', { name: 'Zapisz' }));

    await waitFor(() => {
      expect(api.createDump).toHaveBeenCalledTimes(1);
    });

    expect(api.createDump).toHaveBeenCalledWith(
      expect.objectContaining({
        rawContent: 'Znowu odkładam fakturę za prąd i kup mleko',
        selfReportedEnergy: 'Overwhelmed',
        sourceChannel: 'pwa',
      }),
    );

    expect(screen.getByRole('status')).toHaveTextContent('Zapisano');
    expect(textarea).toHaveValue('');
    expect(onCaptured).toHaveBeenCalledTimes(1);
  });

  it('queues dump locally when offline and shows compact queue counter', async () => {
    const user = userEvent.setup();
    const api = createMockApi();
    const queue = new OfflineDumpQueue({ forceMemoryStorage: true });

    render(<CaptureView api={api} queue={queue} isOnline={false} />);

    const textarea = screen.getByLabelText('Nowa myśl');
    await user.type(textarea, 'Zapis w trybie samolotowym{Control>}{Enter}{/Control}');

    await waitFor(async () => {
      expect(await queue.listPending()).toHaveLength(1);
    });

    expect(api.createDump).not.toHaveBeenCalled();
    expect(screen.getByText('Offline: 1')).toBeInTheDocument();
  });

  it('disables microphone button without rendering explanatory sentence next to it', async () => {
    const api = createMockApi();
    const queue = new OfflineDumpQueue({ forceMemoryStorage: true });

    const { container } = render(<CaptureView api={api} queue={queue} isOnline />);

    await waitFor(() => {
      const micButton = screen.getByRole('button', { name: 'Mikrofon' });
      expect(micButton).toBeDisabled();
      expect(micButton).toHaveAttribute('title', 'Brak obsługi głosu');
    });

    expect(container.textContent).not.toContain('Brak obsługi głosu');
    expect(container.textContent).not.toContain('przeglądarka nie obsługuje');
  });
});
