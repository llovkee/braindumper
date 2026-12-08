import type { EnergyLevel } from '../types/api';

export interface QueuedDumpItem {
  clientGeneratedId: string;
  rawContent: string;
  sourceChannel: string;
  selfReportedEnergy: EnergyLevel | null;
  capturedAt: string;
  attempts: number;
  lastError: string | null;
}

export interface QueueStorageBackend {
  put(item: QueuedDumpItem): Promise<void>;
  getAll(): Promise<QueuedDumpItem[]>;
  delete(clientGeneratedId: string): Promise<void>;
  clear(): Promise<void>;
}

const DB_NAME = 'braindumper-offline-db';
const DB_VERSION = 1;
const STORE_NAME = 'pending_dumps';

export class MemoryQueueStorage implements QueueStorageBackend {
  private readonly items = new Map<string, QueuedDumpItem>();

  public async put(item: QueuedDumpItem): Promise<void> {
    this.items.set(item.clientGeneratedId, { ...item });
  }

  public async getAll(): Promise<QueuedDumpItem[]> {
    return Array.from(this.items.values()).sort((a, b) =>
      a.capturedAt.localeCompare(b.capturedAt),
    );
  }

  public async delete(clientGeneratedId: string): Promise<void> {
    this.items.delete(clientGeneratedId);
  }

  public async clear(): Promise<void> {
    this.items.clear();
  }
}

export class IndexedDbQueueStorage implements QueueStorageBackend {
  private dbPromise: Promise<IDBDatabase> | null = null;

  private openDb(): Promise<IDBDatabase> {
    if (this.dbPromise) {
      return this.dbPromise;
    }
    this.dbPromise = new Promise<IDBDatabase>((resolve, reject) => {
      const request = indexedDB.open(DB_NAME, DB_VERSION);
      request.onupgradeneeded = () => {
        const db = request.result;
        if (!db.objectStoreNames.contains(STORE_NAME)) {
          db.createObjectStore(STORE_NAME, { keyPath: 'clientGeneratedId' });
        }
      };
      request.onsuccess = () => resolve(request.result);
      request.onerror = () => reject(request.error ?? new Error('IndexedDB open failed'));
    });
    return this.dbPromise;
  }

  public async put(item: QueuedDumpItem): Promise<void> {
    const db = await this.openDb();
    await new Promise<void>((resolve, reject) => {
      const tx = db.transaction(STORE_NAME, 'readwrite');
      tx.objectStore(STORE_NAME).put(item);
      tx.oncomplete = () => resolve();
      tx.onerror = () => reject(tx.error ?? new Error('IndexedDB put failed'));
    });
  }

  public async getAll(): Promise<QueuedDumpItem[]> {
    const db = await this.openDb();
    return new Promise<QueuedDumpItem[]>((resolve, reject) => {
      const tx = db.transaction(STORE_NAME, 'readonly');
      const request = tx.objectStore(STORE_NAME).getAll();
      request.onsuccess = () => {
        const rows = (request.result as QueuedDumpItem[]) ?? [];
        resolve(rows.sort((a, b) => a.capturedAt.localeCompare(b.capturedAt)));
      };
      request.onerror = () => reject(request.error ?? new Error('IndexedDB getAll failed'));
    });
  }

  public async delete(clientGeneratedId: string): Promise<void> {
    const db = await this.openDb();
    await new Promise<void>((resolve, reject) => {
      const tx = db.transaction(STORE_NAME, 'readwrite');
      tx.objectStore(STORE_NAME).delete(clientGeneratedId);
      tx.oncomplete = () => resolve();
      tx.onerror = () => reject(tx.error ?? new Error('IndexedDB delete failed'));
    });
  }

  public async clear(): Promise<void> {
    const db = await this.openDb();
    await new Promise<void>((resolve, reject) => {
      const tx = db.transaction(STORE_NAME, 'readwrite');
      tx.objectStore(STORE_NAME).clear();
      tx.oncomplete = () => resolve();
      tx.onerror = () => reject(tx.error ?? new Error('IndexedDB clear failed'));
    });
  }
}

export function createQueueStorageBackend(forceMemory: boolean): QueueStorageBackend {
  if (forceMemory || typeof indexedDB === 'undefined') {
    return new MemoryQueueStorage();
  }
  return new IndexedDbQueueStorage();
}
