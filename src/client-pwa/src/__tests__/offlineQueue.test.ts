import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '../services/apiClient';
import { OfflineDumpQueue } from '../services/offlineQueue';
import type { CreateDumpRequest, CreateDumpResponse } from '../types/api';

function makeDumpResponse(
  request: CreateDumpRequest,
  overrides: Partial<CreateDumpResponse> = {},
): CreateDumpResponse {
  return {
    dumpId: `dump-${request.clientGeneratedId ?? '1'}`,
    clientGeneratedId: request.clientGeneratedId ?? null,
    status: 'Queued',
    capturedAt: request.capturedAt ?? new Date().toISOString(),
    isDuplicate: false,
    ...overrides,
  };
}

describe('OfflineDumpQueue', () => {
  it('queues dumps offline with a generated UUID clientGeneratedId', async () => {
    const queue = new OfflineDumpQueue({ forceMemoryStorage: true });

    const first = await queue.enqueue({
      rawContent: 'Opłać fakturę za prąd',
      selfReportedEnergy: 'Overwhelmed',
    });
    const second = await queue.enqueue({
      rawContent: 'Kup mleko',
      selfReportedEnergy: 'Low',
    });

    expect(first.clientGeneratedId).toMatch(
      /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i,
    );
    expect(first.clientGeneratedId).not.toBe(second.clientGeneratedId);

    const pending = await queue.listPending();
    expect(pending).toHaveLength(2);
    expect(pending[0]?.rawContent).toBe('Opłać fakturę za prąd');
    expect(pending[1]?.rawContent).toBe('Kup mleko');
  });

  it('flushes queued dumps idempotently when reconnecting online', async () => {
    const queue = new OfflineDumpQueue({ forceMemoryStorage: true });
    const itemA = await queue.enqueue({ rawContent: 'Pierwsza myśl offline' });
    const itemB = await queue.enqueue({ rawContent: 'Druga myśl offline' });

    const submittedIds: string[] = [];
    const submit = vi.fn(async (req: CreateDumpRequest) => {
      submittedIds.push(req.clientGeneratedId ?? '');
      return makeDumpResponse(req, {
        isDuplicate: req.clientGeneratedId === itemB.clientGeneratedId,
      });
    });

    const result = await queue.flush(submit);

    expect(submit).toHaveBeenCalledTimes(2);
    expect(submittedIds).toEqual([itemA.clientGeneratedId, itemB.clientGeneratedId]);
    expect(result.syncedCount).toBe(1);
    expect(result.duplicateCount).toBe(1);
    expect(result.remainingCount).toBe(0);
    expect(await queue.listPending()).toHaveLength(0);
  });

  it('retains items on transient network failure and syncs them on online event', async () => {
    const queue = new OfflineDumpQueue({ forceMemoryStorage: true });
    const queued = await queue.enqueue({ rawContent: 'Myśl w tunelu bez zasięgu' });

    const failingSubmit = vi.fn(async () => {
      throw new ApiError('Offline', 0, { title: 'Offline' }, true);
    });

    const failedResult = await queue.flush(failingSubmit);
    expect(failedResult.failedCount).toBe(1);
    expect(failedResult.remainingCount).toBe(1);

    const pendingAfterFail = await queue.listPending();
    expect(pendingAfterFail[0]?.attempts).toBe(1);
    expect(pendingAfterFail[0]?.clientGeneratedId).toBe(queued.clientGeneratedId);

    const listeners = new Map<string, Set<() => void>>();
    const fakeWindow = {
      addEventListener: (event: string, cb: EventListenerOrEventListenerObject) => {
        const set = listeners.get(event) ?? new Set<() => void>();
        if (typeof cb === 'function') {
          set.add(cb as () => void);
        }
        listeners.set(event, set);
      },
      removeEventListener: (event: string, cb: EventListenerOrEventListenerObject) => {
        if (typeof cb === 'function') {
          listeners.get(event)?.delete(cb as () => void);
        }
      },
    };

    let online = false;
    const recoveredSubmit = vi.fn(async (req: CreateDumpRequest) => makeDumpResponse(req));
    const onFlush = vi.fn();

    const detach = queue.attachAutoSync(recoveredSubmit, {
      targetWindow: fakeWindow,
      isOnline: () => online,
      onFlush,
    });

    expect(recoveredSubmit).not.toHaveBeenCalled();

    online = true;
    for (const cb of listeners.get('online') ?? []) {
      cb();
    }

    await vi.waitFor(() => {
      expect(onFlush).toHaveBeenCalledTimes(1);
    });

    expect(recoveredSubmit).toHaveBeenCalledWith(
      expect.objectContaining({
        clientGeneratedId: queued.clientGeneratedId,
        rawContent: 'Myśl w tunelu bez zasięgu',
      }),
    );
    expect(await queue.listPending()).toHaveLength(0);
    detach();
  });
});
