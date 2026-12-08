import { useCallback, useEffect, useState } from 'react';
import { EnergySelector } from '../components/EnergySelector';
import { FocusAtomCard, type AtomQuickAction } from '../components/FocusAtomCard';
import { NoticeBar } from '../components/NoticeBar';
import { ReviewCardPanel } from '../components/ReviewCardPanel';
import { apiClient, type ApiClient } from '../services/apiClient';
import type { EnergyLevel, SurfacedItemDto, SurfaceResponse } from '../types/api';
import { ENERGY_LABELS } from '../utils/labels';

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
        setErrorMessage(error instanceof Error ? error.message : 'Błąd ładowania');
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
        setNotice('Ukończono');
      } else if (action === 'defer') {
        await api.deferAtom(atomId, {});
        setNotice('Odłożono');
      } else {
        await api.archiveAtom(atomId);
        setNotice('Zarchiwizowano');
      }
      await loadSurface(selectedEnergy);
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd zapisu');
    } finally {
      setBusyAtomId(null);
    }
  }

  async function handleReviewRate(atomId: string, quality: number): Promise<void> {
    setBusyAtomId(atomId);
    setErrorMessage(null);
    try {
      await api.reviewAtom(atomId, { quality });
      setNotice('Zapisano ocenę');
      await loadSurface(selectedEnergy);
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd zapisu');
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
        <h1 id="surface-heading" className="section-heading">
          Teraz
        </h1>
        {surface ? (
          <span className="tag tag--accent">{ENERGY_LABELS[surface.effectiveEnergy]}</span>
        ) : null}
      </div>

      <div className="row-between">
        <EnergySelector
          value={selectedEnergy ?? effectiveEnergy}
          onChange={handleEnergyChange}
          allowClear={selectedEnergy !== null}
          label="Energia"
        />
        {selectedEnergy !== null ? (
          <button
            type="button"
            className="btn btn--sm btn--ghost"
            onClick={() => handleEnergyChange(null)}
          >
            Auto
          </button>
        ) : null}
      </div>

      {notice ? <NoticeBar tone="ok" message={notice} /> : null}
      {errorMessage ? <NoticeBar tone="warn" message={errorMessage} /> : null}

      {isLoading && !surface ? (
        <div className="panel--flat">
          <p className="muted-text">Ładowanie...</p>
        </div>
      ) : null}

      {!isLoading && visibleItems.length === 0 ? (
        <div className="panel--flat">
          <p className="muted-text">Brak zadań</p>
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
