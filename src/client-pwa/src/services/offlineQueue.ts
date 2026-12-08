import type { CreateDumpRequest, CreateDumpResponse, EnergyLevel } from '../types/api';
import { ApiError } from './apiClient';
import {
  createQueueStorageBackend,
  MemoryQueueStorage,
  type QueuedDumpItem,
  type QueueStorageBackend,
} from './offlineQueueStorage';

export type { QueuedDumpItem } from './offlineQueueStorage';

export interface FlushResult {
  syncedCount: number;
  duplicateCount: number;
  remainingCount: number;
  failedCount: number;
  responses: CreateDumpResponse[];
}

export type QueueChangeListener = (pendingItems: QueuedDumpItem[]) => void;
export type DumpSubmitter = (request: CreateDumpRequest) => Promise<CreateDumpResponse>;

export function generateClientDumpId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  const bytes = new Uint8Array(16);
  if (typeof crypto !== 'undefined' && typeof crypto.getRandomValues === 'function') {
    crypto.getRandomValues(bytes);
  } else {
    for (let i = 0; i < bytes.length; i += 1) {
      bytes[i] = Math.floor(Math.random() * 256);
    }
  }
  bytes[6] = ((bytes[6] ?? 0) & 0x0f) | 0x40;
  bytes[8] = ((bytes[8] ?? 0) & 0x3f) | 0x80;
  const hex = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

function isPermanentClientError(error: unknown): boolean {
  return error instanceof ApiError && !error.isNetworkError && error.status >= 400 && error.status < 500;
}

export class OfflineDumpQueue {
  private storage: QueueStorageBackend;
  private readonly listeners = new Set<QueueChangeListener>();
  private activeFlush: Promise<FlushResult> | null = null;

  public constructor(options: { forceMemoryStorage?: boolean } = {}) {
    this.storage = createQueueStorageBackend(options.forceMemoryStorage ?? false);
  }

  private async withFallback<T>(operation: (backend: QueueStorageBackend) => Promise<T>): Promise<T> {
    try {
      return await operation(this.storage);
    } catch {
      if (!(this.storage instanceof MemoryQueueStorage)) {
        this.storage = new MemoryQueueStorage();
        return operation(this.storage);
      }
      throw new Error('Offline queue storage operation failed.');
    }
  }

  private async notifyListeners(): Promise<void> {
    const items = await this.listPending();
    for (const listener of this.listeners) {
      listener(items);
    }
  }

  public subscribe(listener: QueueChangeListener): () => void {
    this.listeners.add(listener);
    void this.listPending().then((items) => listener(items));
    return () => {
      this.listeners.delete(listener);
    };
  }

  public async enqueue(input: {
    rawContent: string;
    selfReportedEnergy?: EnergyLevel | null;
    sourceChannel?: string;
    capturedAt?: string;
    clientGeneratedId?: string;
  }): Promise<QueuedDumpItem> {
    const item: QueuedDumpItem = {
      clientGeneratedId: input.clientGeneratedId ?? generateClientDumpId(),
      rawContent: input.rawContent,
      sourceChannel: input.sourceChannel ?? 'pwa',
      selfReportedEnergy: input.selfReportedEnergy ?? null,
      capturedAt: input.capturedAt ?? new Date().toISOString(),
      attempts: 0,
      lastError: null,
    };

    await this.withFallback((backend) => backend.put(item));
    await this.notifyListeners();
    return item;
  }

  public async listPending(): Promise<QueuedDumpItem[]> {
    return this.withFallback((backend) => backend.getAll());
  }

  public async remove(clientGeneratedId: string): Promise<void> {
    await this.withFallback((backend) => backend.delete(clientGeneratedId));
    await this.notifyListeners();
  }

  public async clear(): Promise<void> {
    await this.withFallback((backend) => backend.clear());
    await this.notifyListeners();
  }

  public async flush(submit: DumpSubmitter): Promise<FlushResult> {
    if (this.activeFlush) {
      return this.activeFlush;
    }

    this.activeFlush = this.runFlush(submit).finally(() => {
      this.activeFlush = null;
    });
    return this.activeFlush;
  }

  private async runFlush(submit: DumpSubmitter): Promise<FlushResult> {
    const pending = await this.listPending();
    const responses: CreateDumpResponse[] = [];
    let syncedCount = 0;
    let duplicateCount = 0;
    let failedCount = 0;

    for (const item of pending) {
      try {
        const response = await submit({
          rawContent: item.rawContent,
          clientGeneratedId: item.clientGeneratedId,
          sourceChannel: item.sourceChannel,
          selfReportedEnergy: item.selfReportedEnergy,
          capturedAt: item.capturedAt,
        });
        responses.push(response);
        if (response.isDuplicate) {
          duplicateCount += 1;
        } else {
          syncedCount += 1;
        }
        await this.withFallback((backend) => backend.delete(item.clientGeneratedId));
      } catch (error) {
        failedCount += 1;
        const message = error instanceof Error ? error.message : 'Nie udało się wysłać';
        if (isPermanentClientError(error)) {
          await this.withFallback((backend) => backend.delete(item.clientGeneratedId));
          continue;
        }
        await this.withFallback((backend) =>
          backend.put({
            ...item,
            attempts: item.attempts + 1,
            lastError: message,
          }),
        );
      }
    }

    const remaining = await this.listPending();
    await this.notifyListeners();

    return {
      syncedCount,
      duplicateCount,
      remainingCount: remaining.length,
      failedCount,
      responses,
    };
  }

  public attachAutoSync(
    submit: DumpSubmitter,
    options: {
      onFlush?: (result: FlushResult) => void;
      targetWindow?: Pick<Window, 'addEventListener' | 'removeEventListener'>;
      isOnline?: () => boolean;
    } = {},
  ): () => void {
    const win = options.targetWindow ?? (typeof window !== 'undefined' ? window : undefined);
    const checkOnline =
      options.isOnline ??
      (() => (typeof navigator === 'undefined' ? true : navigator.onLine !== false));

    const triggerFlush = () => {
      if (!checkOnline()) {
        return;
      }
      void this.flush(submit).then((result) => {
        if (result.syncedCount > 0 || result.duplicateCount > 0) {
          options.onFlush?.(result);
        }
      });
    };

    triggerFlush();

    if (!win) {
      return () => undefined;
    }

    win.addEventListener('online', triggerFlush);
    return () => {
      win.removeEventListener('online', triggerFlush);
    };
  }
}

export const offlineDumpQueue = new OfflineDumpQueue();
