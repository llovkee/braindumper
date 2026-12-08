import { useEffect, useState } from 'react';
import type { NoticeTone } from '../components/NoticeBar';
import type { RecentCaptureItem } from '../components/RecentCapturesPanel';
import { ApiError, type ApiClient } from '../services/apiClient';
import {
  generateClientDumpId,
  type OfflineDumpQueue,
  type QueuedDumpItem,
} from '../services/offlineQueue';
import type { EnergyLevel } from '../types/api';

export interface FeedbackState {
  tone: NoticeTone;
  message: string;
}

export interface UseDumpSubmissionOptions {
  api: ApiClient;
  queue: OfflineDumpQueue;
  isOnline: boolean;
  onCaptured?: (item: RecentCaptureItem) => void;
}

interface DumpDraft {
  rawContent: string;
  selfReportedEnergy: EnergyLevel | null;
  clientGeneratedId: string;
  capturedAt: string;
  sourceChannel: 'pwa';
}

function shouldFallbackToQueue(error: unknown): boolean {
  return !(error instanceof ApiError) || error.isNetworkError || error.status >= 500;
}

function formatPreview(content: string): string {
  return content.length > 90 ? `${content.slice(0, 90)}...` : content;
}

function createDumpDraft(rawContent: string, energy: EnergyLevel | null): DumpDraft {
  return {
    rawContent,
    selfReportedEnergy: energy,
    clientGeneratedId: generateClientDumpId(),
    capturedAt: new Date().toISOString(),
    sourceChannel: 'pwa',
  };
}

export function useDumpSubmission({
  api,
  queue,
  isOnline,
  onCaptured,
}: UseDumpSubmissionOptions) {
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [isSyncing, setIsSyncing] = useState(false);
  const [pendingItems, setPendingItems] = useState<QueuedDumpItem[]>([]);
  const [feedback, setFeedback] = useState<FeedbackState | null>(null);

  useEffect(() => {
    return queue.subscribe((items) => setPendingItems(items));
  }, [queue]);

  async function enqueueLocally(draft: DumpDraft, nextFeedback: FeedbackState): Promise<boolean> {
    await queue.enqueue(draft);
    setFeedback(nextFeedback);
    return true;
  }

  async function submitOnline(draft: DumpDraft): Promise<boolean> {
    try {
      const created = await api.createDump(draft);
      setFeedback({
        tone: 'ok',
        message: 'Zapisano',
      });
      onCaptured?.({
        dumpId: created.dumpId,
        preview: formatPreview(draft.rawContent),
        status: created.status,
        capturedAt: created.capturedAt,
      });
      return true;
    } catch (error) {
      if (shouldFallbackToQueue(error)) {
        return enqueueLocally(draft, {
          tone: 'warn',
          message: 'Zapisano offline',
        });
      }
      setFeedback({
        tone: 'warn',
        message: error instanceof Error ? error.message : 'Błąd zapisu',
      });
      return false;
    }
  }

  async function submitDump(rawContent: string, energy: EnergyLevel | null): Promise<boolean> {
    const trimmed = rawContent.trim();
    if (!trimmed || isSubmitting) {
      return false;
    }

    setIsSubmitting(true);
    try {
      const draft = createDumpDraft(trimmed, energy);
      if (!isOnline) {
        return await enqueueLocally(draft, {
          tone: 'neutral',
          message: 'Zapisano offline',
        });
      }
      return await submitOnline(draft);
    } finally {
      setIsSubmitting(false);
    }
  }

  async function syncOfflineQueue(): Promise<void> {
    if (isSyncing) {
      return;
    }
    setIsSyncing(true);
    try {
      const result = await queue.flush((request) => api.createDump(request));
      const totalSynced = result.syncedCount + result.duplicateCount;
      if (totalSynced > 0) {
        setFeedback({
          tone: 'ok',
          message: `Zsynchronizowano (${totalSynced})`,
        });
      }
    } finally {
      setIsSyncing(false);
    }
  }

  return {
    isSubmitting,
    isSyncing,
    pendingItems,
    feedback,
    submitDump,
    syncOfflineQueue,
  };
}
