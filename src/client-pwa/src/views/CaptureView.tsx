import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from 'react';
import { EnergySelector } from '../components/EnergySelector';
import {
  RecentCapturesPanel,
  type RecentCaptureItem,
} from '../components/RecentCapturesPanel';
import { StatusBanner } from '../components/StatusBanner';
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
      <div className="stack-sm">
        <h1 id="capture-heading" className="section-heading">
          Zrzut myśli
        </h1>
        <p className="muted-text">
          Wyrzuć wszystko naraz — bez kategoryzowania. System rozbije i uporządkuje to w tle.
        </p>
      </div>

      <form className="card stack-md" onSubmit={handleFormSubmit}>
        <label htmlFor="dump-textarea" className="micro-text">
          Co teraz zaprząta Ci głowę? (Ctrl+Enter, aby zapisać)
        </label>
        <textarea
          id="dump-textarea"
          ref={textareaRef}
          className="capture-textarea"
          value={content}
          onChange={(event) => setContent(event.target.value)}
          onKeyDown={handleKeyDown}
          placeholder="Np. Muszę opłacić fakturę za prąd i strasznie to odkładam, kup mleko oraz pomóż zapamiętać różnicę między przychodem a dochodem…"
          autoFocus
        />

        {voice.interimTranscript ? (
          <p className="micro-text" aria-live="polite">
            Słyszę: „{voice.interimTranscript}”
          </p>
        ) : null}

        {voice.error ? <StatusBanner tone="neutral" message={voice.error} /> : null}

        <div className="stack-sm">
          <span className="micro-text">Opcjonalnie: ile masz teraz energii?</span>
          <EnergySelector
            value={energy}
            onChange={setEnergy}
            allowClear
            label="Opcjonalny poziom energii przy zrzucie"
          />
        </div>

        <div className="row-between">
          <div className="row-wrap">
            <button
              type="button"
              className={`btn btn--sm${voice.isListening ? ' btn--warm' : ''}`}
              disabled={!voice.isSupported}
              title={voice.unavailableReason ?? 'Dyktuj głosem (Web Speech API)'}
              onClick={voice.toggle}
            >
              {voice.isListening ? 'Zatrzymaj mikrofon' : 'Mikrofon'}
            </button>
            {!voice.isSupported && voice.unavailableReason ? (
              <span className="micro-text">{voice.unavailableReason}</span>
            ) : null}
          </div>

          <button
            type="submit"
            className="btn btn--primary"
            disabled={isSubmitting || content.trim().length === 0}
          >
            {isSubmitting ? 'Zapisywanie…' : 'Zapisz myśl'}
          </button>
        </div>
      </form>

      {feedback ? <StatusBanner tone={feedback.tone} message={feedback.message} /> : null}

      {pendingItems.length > 0 ? (
        <StatusBanner
          tone="neutral"
          message={`Kolejka offline: ${pendingItems.length} ${
            pendingItems.length === 1 ? 'zrzut czeka' : 'zrzuty czekają'
          } na synchronizację.`}
          action={
            isOnline ? (
              <button
                type="button"
                className="btn btn--sm btn--soft"
                disabled={isSyncing}
                onClick={() => void syncOfflineQueue()}
              >
                {isSyncing ? 'Synchronizacja…' : 'Wyślij teraz'}
              </button>
            ) : (
              <span className="pill">Tryb offline</span>
            )
          }
        />
      ) : null}

      <RecentCapturesPanel items={recentCaptures} />
    </section>
  );
}
