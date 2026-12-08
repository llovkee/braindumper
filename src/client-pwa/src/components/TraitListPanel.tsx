import type { BehavioralTraitDto, TraitOverrideState } from '../types/api';
import { TRAIT_OVERRIDE_LABELS } from '../utils/labels';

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
      {isLoading && traits.length === 0 ? <p className="muted-text">Wczytywanie wniosków…</p> : null}

      {!isLoading && traits.length === 0 ? (
        <div className="card card--subtle">
          <p className="muted-text">
            System nie zgromadził jeszcze wystarczającej historii do syntezy wniosków behawioralnych.
          </p>
        </div>
      ) : null}

      {traits.map((trait) => {
        const isBusy = busyId === trait.id;
        const confidencePercent = Math.round(Math.max(0, Math.min(1, trait.confidence)) * 100);

        return (
          <article key={trait.id} className="card stack-md">
            <div className="row-between">
              <div className="stack-sm">
                <div className="row-wrap">
                  <h2 className="sub-heading">{trait.key}</h2>
                  <span
                    className={`pill${trait.overrideState === 'Pinned' ? ' pill--accent' : ''}`}
                  >
                    {TRAIT_OVERRIDE_LABELS[trait.overrideState]}
                  </span>
                </div>
                <p style={{ margin: 0 }}>{trait.value}</p>
              </div>

              <div className="row-wrap">
                <span className="micro-text">Pewność {confidencePercent}%</span>
                <span className="confidence-bar" aria-hidden="true">
                  <span
                    className="confidence-fill"
                    style={{ width: `${confidencePercent}%`, display: 'block' }}
                  />
                </span>
              </div>
            </div>

            <p className="muted-text">
              <strong>Dowody:</strong> {trait.evidenceSummary}
            </p>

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
                {trait.overrideState === 'Dismissed' ? 'Przywróć' : 'Odrzuć'}
              </button>
            </div>
          </article>
        );
      })}
    </div>
  );
}
