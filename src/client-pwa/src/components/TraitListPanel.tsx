import type { BehavioralTraitDto, TraitOverrideState } from '../types/api';
import { TRAIT_KEY_LABELS, TRAIT_OVERRIDE_LABELS } from '../utils/labels';

export interface TraitListPanelProps {
  traits: BehavioralTraitDto[];
  isLoading: boolean;
  busyId: string | null;
  onOverrideTrait: (traitId: string, state: TraitOverrideState) => Promise<void>;
}

export function TraitListPanel({
  traits,
  isLoading,
  busyId,
  onOverrideTrait,
}: TraitListPanelProps) {
  return (
    <div className="stack-md">
      {isLoading && traits.length === 0 ? <p className="muted-text">Ładowanie...</p> : null}

      {!isLoading && traits.length === 0 ? (
        <div className="panel--flat">
          <p className="muted-text">Brak cech</p>
        </div>
      ) : null}

      {traits.map((trait) => {
        const isBusy = busyId === trait.id;
        const confidencePercent = Math.round(Math.max(0, Math.min(1, trait.confidence)) * 100);
        const traitLabel = TRAIT_KEY_LABELS[trait.key] ?? trait.key;

        return (
          <article key={trait.id} className="panel stack-md">
            <div className="row-between">
              <div className="stack-sm">
                <div className="row-wrap">
                  <h2 className="sub-heading">{traitLabel}</h2>
                  <span className={`tag${trait.overrideState === 'Pinned' ? ' tag--accent' : ''}`}>
                    {TRAIT_OVERRIDE_LABELS[trait.overrideState]}
                  </span>
                </div>
                <p className="muted-text">{trait.value}</p>
              </div>

              <div className="row-wrap">
                <span className="mono-text">{confidencePercent}%</span>
                <span className="confidence-bar" aria-hidden="true">
                  <span
                    className="confidence-fill"
                    style={{ width: `${confidencePercent}%`, display: 'block' }}
                  />
                </span>
              </div>
            </div>

            {trait.evidenceSummary ? (
              <details className="disclosure-inline">
                <summary className="disclosure-summary">Źródło</summary>
                <p className="muted-text disclosure-body">{trait.evidenceSummary}</p>
              </details>
            ) : null}

            <div className="row-wrap">
              <button
                type="button"
                className={`btn btn--sm${trait.overrideState === 'Pinned' ? ' btn--soft' : ''}`}
                disabled={isBusy}
                onClick={() =>
                  void onOverrideTrait(
                    trait.id,
                    trait.overrideState === 'Pinned' ? 'Active' : 'Pinned',
                  )
                }
              >
                {trait.overrideState === 'Pinned' ? 'Odepnij' : 'Przypnij'}
              </button>
              <button
                type="button"
                className="btn btn--sm btn--ghost"
                disabled={isBusy}
                onClick={() =>
                  void onOverrideTrait(
                    trait.id,
                    trait.overrideState === 'Dismissed' ? 'Active' : 'Dismissed',
                  )
                }
              >
                {trait.overrideState === 'Dismissed' ? 'Przywróć' : 'Ukryj'}
              </button>
            </div>
          </article>
        );
      })}
    </div>
  );
}
