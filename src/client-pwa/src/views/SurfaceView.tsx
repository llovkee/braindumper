import { useCallback, useEffect, useState } from 'react';
import { EnergySelector } from '../components/EnergySelector';
import { FocusAtomCard, type AtomQuickAction } from '../components/FocusAtomCard';
import { ReviewCardPanel } from '../components/ReviewCardPanel';
import { StatusBanner } from '../components/StatusBanner';
import { apiClient, type ApiClient } from '../services/apiClient';
import type { EnergyLevel, SurfacedItemDto, SurfaceResponse } from '../types/api';
import { ENERGY_LABELS, FOCUS_MODE_LABELS } from '../utils/labels';

export interface SurfaceViewProps {
  api?: ApiClient;
  refreshToken?: number;
}

const MAX_NORMAL_ITEMS = 5;
const MAX_OVERWHELMED_ITEMS = 2;

export function SurfaceView({ api = apiClient, refreshToken = 0 }: SurfaceViewProps) {
  const [selectedEnergy, setSelectedEnergy] = useState<EnergyLevel | null>(null);
  const [surface, setSurface] = useState<SurfaceResponse | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [busyAtomId, setBusyAtomId] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const loadSurface = useCallback(
    async (energyOverride: EnergyLevel | null) => {
      setIsLoading(true);
      setErrorMessage(null);
      try {
        const data = await api.getSurface(energyOverride ?? undefined);
        setSurface(data);
      } catch (error) {
        setErrorMessage(
          error instanceof Error ? error.message : 'Nie udało się pobrać widoku Teraz.',
        );
      } finally {
        setIsLoading(false);
      }
    },
    [api],
  );

  useEffect(() => {
    void loadSurface(selectedEnergy);
  }, [loadSurface, selectedEnergy, refreshToken]);

  function handleEnergyChange(nextEnergy: EnergyLevel | null): void {
    setSelectedEnergy(nextEnergy);
    setNotice(null);
  }

  async function handleAtomAction(atomId: string, action: AtomQuickAction): Promise<void> {
    setBusyAtomId(atomId);
    setErrorMessage(null);
    try {
      if (action === 'complete') {
        await api.completeAtom(atomId);
        setNotice('Domknięto. Jedna otwarta pętla mniej.');
      } else if (action === 'defer') {
        await api.deferAtom(atomId, {});
        setNotice('Odłożono łagodnie na później.');
      } else {
        await api.archiveAtom(atomId);
        setNotice('Odpuszczono bez poczucia winy i zarchiwizowano.');
      }
      await loadSurface(selectedEnergy);
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Nie udało się zapisać zmiany.');
    } finally {
      setBusyAtomId(null);
    }
  }

  async function handleReviewRate(atomId: string, quality: number): Promise<void> {
    setBusyAtomId(atomId);
    setErrorMessage(null);
    try {
      await api.reviewAtom(atomId, { quality });
      setNotice('Zapisano powtórkę i zaplanowano kolejny termin.');
      await loadSurface(selectedEnergy);
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Nie udało się zapisać powtórki.');
    } finally {
      setBusyAtomId(null);
    }
  }

  const effectiveEnergy = surface?.effectiveEnergy ?? selectedEnergy ?? 'Medium';
  const isOverwhelmed = effectiveEnergy === 'Overwhelmed';
  const maxVisible = isOverwhelmed ? MAX_OVERWHELMED_ITEMS : MAX_NORMAL_ITEMS;
  const visibleItems: SurfacedItemDto[] = (surface?.focusItems ?? []).slice(0, maxVisible);

  return (
    <section className="view-narrow stack-lg" aria-labelledby="surface-heading">
      <div className="row-between">
        <div className="stack-sm">
          <h1 id="surface-heading" className="section-heading">
            Teraz
          </h1>
          <p className="muted-text">
            Spokojna lista maksymalnie {maxVisible} rzeczy dopasowanych do Twojej energii.
          </p>
        </div>
        {surface ? (
          <span className="pill pill--accent">
            {ENERGY_LABELS[surface.effectiveEnergy]} · {FOCUS_MODE_LABELS[surface.focusMode]}
          </span>
        ) : null}
      </div>

      <div className="card card--subtle stack-sm">
        <div className="row-between">
          <span className="micro-text">Dopasuj do swojej bieżącej energii:</span>
          {selectedEnergy !== null ? (
            <button
              type="button"
              className="btn btn--sm btn--ghost"
              onClick={() => handleEnergyChange(null)}
            >
              Wróć do trybu automatycznego
            </button>
          ) : null}
        </div>
        <EnergySelector
          value={selectedEnergy ?? effectiveEnergy}
          onChange={handleEnergyChange}
          allowClear={selectedEnergy !== null}
          label="Filtr poziomu energii w widoku Teraz"
        />
      </div>

      {isOverwhelmed ? (
        <div
          className="card card--protective stack-sm"
          role="region"
          aria-label="Tryb ochrony poznawczej"
        >
          <h2 className="sub-heading">Tryb ochrony poznawczej</h2>
          <p className="muted-text">
            Złożone zadania zostały schowane. Wybierz co najwyżej jeden prosty, dwuminutowy
            mikrokrok — cała reszta może spokojnie poczekać.
          </p>
        </div>
      ) : null}

      {notice ? <StatusBanner tone="calm" message={notice} /> : null}
      {errorMessage ? <StatusBanner tone="warm" message={errorMessage} /> : null}

      {isLoading && !surface ? (
        <div className="card card--subtle">
          <p className="muted-text">Dobieranie spokojnych propozycji…</p>
        </div>
      ) : null}

      {!isLoading && visibleItems.length === 0 ? (
        <div className="card stack-sm">
          <h2 className="sub-heading">Cisza na liście</h2>
          <p className="muted-text">
            Brak otwartych spraw dla wybranego poziomu energii. Możesz odpocząć lub przejść do
            zakładki Zrzut.
          </p>
        </div>
      ) : null}

      <div className="stack-md">
        {visibleItems.map((item) => (
          <FocusAtomCard
            key={item.atom.id}
            item={item}
            isOverwhelmed={isOverwhelmed}
            isBusy={busyAtomId === item.atom.id}
            onAction={handleAtomAction}
          />
        ))}
      </div>

      {!isOverwhelmed && surface ? (
        <ReviewCardPanel
          reviews={surface.dueReviews}
          busyAtomId={busyAtomId}
          onRateReview={handleReviewRate}
        />
      ) : null}
    </section>
  );
}
