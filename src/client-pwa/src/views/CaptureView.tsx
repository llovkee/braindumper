import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from 'react';
import { EnergySelector } from '../components/EnergySelector';
import { NoticeBar } from '../components/NoticeBar';
import {
  RecentCapturesPanel,
  type RecentCaptureItem,
} from '../components/RecentCapturesPanel';
import { useDumpSubmission } from '../hooks/useDumpSubmission';
import { useVoiceCapture } from '../hooks/useVoiceCapture';
import { apiClient, type ApiClient } from '../services/apiClient';
import { offlineDumpQueue, type OfflineDumpQueue } from '../services/offlineQueue';
import type { EnergyLevel } from '../types/api';

export type { RecentCaptureItem } from '../components/RecentCapturesPanel';

export interface CaptureViewProps {
  api?: ApiClient;
  queue?: OfflineDumpQueue;
  isOnline?: boolean;
  recentCaptures?: RecentCaptureItem[];
  onCaptured?: (item: RecentCaptureItem) => void;
}

export function CaptureView({
  api = apiClient,
  queue = offlineDumpQueue,
  isOnline = true,
  recentCaptures = [],
  onCaptured,
}: CaptureViewProps) {
  const [content, setContent] = useState('');
  const [energy, setEnergy] = useState<EnergyLevel | null>(null);
  const textareaRef = useRef<HTMLTextAreaElement | null>(null);

  const { isSubmitting, isSyncing, pendingItems, feedback, submitDump, syncOfflineQueue } =
    useDumpSubmission({ api, queue, isOnline, onCaptured });

  useEffect(() => {
    textareaRef.current?.focus();
  }, []);

  const voice = useVoiceCapture((spokenText) => {
    setContent((prev) => (prev.trim().length > 0 ? `${prev.trim()} ${spokenText}` : spokenText));
  });

  async function handleSubmit(): Promise<void> {
    const accepted = await submitDump(content, energy);
    if (accepted) {
      setContent('');
    }
    textareaRef.current?.focus();
  }

  function handleFormSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    void handleSubmit();
  }

  function handleKeyDown(event: KeyboardEvent<HTMLTextAreaElement>): void {
    if ((event.ctrlKey || event.metaKey) && event.key === 'Enter') {
      event.preventDefault();
      void handleSubmit();
    }
  }

  return (
    <section className="view-narrow stack-lg" aria-labelledby="capture-heading">
      <h1 id="capture-heading" className="section-heading">
        Zrzut
      </h1>

      <form className="panel stack-md" onSubmit={handleFormSubmit}>
        <textarea
          id="dump-textarea"
          ref={textareaRef}
          className="capture-textarea"
          aria-label="Nowa myśl"
          placeholder="Nowa myśl..."
          value={content}
          onChange={(event) => setContent(event.target.value)}
          onKeyDown={handleKeyDown}
          autoFocus
        />

        {voice.interimTranscript ? (
          <p className="micro-text" aria-live="polite">
            {voice.interimTranscript}
          </p>
        ) : null}

        {voice.error ? <NoticeBar tone="warn" message={voice.error} /> : null}

        <div className="row-between">
          <EnergySelector value={energy} onChange={setEnergy} allowClear label="Energia" />

          <div className="row-wrap">
            <button
              type="button"
              className={`btn btn--sm${voice.isListening ? ' btn--warn' : ' btn--ghost'}`}
              disabled={!voice.isSupported}
              title={voice.unavailableReason ?? 'Mikrofon'}
              onClick={voice.toggle}
            >
              {voice.isListening ? 'Stop' : 'Mikrofon'}
            </button>

            <button
              type="submit"
              className="btn btn--primary btn--sm"
              title="Ctrl+Enter"
              disabled={isSubmitting || content.trim().length === 0}
            >
              {isSubmitting ? 'Zapisywanie...' : 'Zapisz'}
            </button>
          </div>
        </div>
      </form>

      {feedback ? <NoticeBar tone={feedback.tone} message={feedback.message} /> : null}

      {pendingItems.length > 0 ? (
        <NoticeBar
          tone="neutral"
          message={`Offline: ${pendingItems.length}`}
          action={
            isOnline ? (
              <button
                type="button"
                className="btn btn--sm btn--soft"
                disabled={isSyncing}
                onClick={() => void syncOfflineQueue()}
              >
                {isSyncing ? 'Wysyłanie...' : 'Wyślij'}
              </button>
            ) : null
          }
        />
      ) : null}

      <RecentCapturesPanel items={recentCaptures} />
    </section>
  );
}
