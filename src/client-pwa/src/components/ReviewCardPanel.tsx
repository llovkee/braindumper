import { useState } from 'react';
import type { ReviewCardDto } from '../types/api';
import { REVIEW_QUALITY_OPTIONS } from '../utils/labels';

export interface ReviewCardPanelProps {
  reviews: ReviewCardDto[];
  busyAtomId: string | null;
  onRateReview: (atomId: string, quality: number) => Promise<void>;
}

export function ReviewCardPanel({
  reviews,
  busyAtomId,
  onRateReview,
}: ReviewCardPanelProps) {
  const [revealedIds, setRevealedIds] = useState<Record<string, boolean>>({});

  if (reviews.length === 0) {
    return null;
  }

  function reveal(atomId: string): void {
    setRevealedIds((prev) => ({ ...prev, [atomId]: true }));
  }

  return (
    <div className="stack-md" aria-labelledby="reviews-heading">
      <h2 id="reviews-heading" className="sub-heading">
        Powtórki ({reviews.length})
      </h2>

      {reviews.map((card) => {
        const isRevealed = Boolean(revealedIds[card.atomId]);
        const isBusy = busyAtomId === card.atomId;

        return (
          <article key={card.atomId} className="panel stack-md">
            <div className="row-between">
              <h3 className="sub-heading">{card.title}</h3>
              <span className="tag mono-text">{card.spacedRepetition.intervalDays}d</span>
            </div>

            {!isRevealed ? (
              <div>
                <button
                  type="button"
                  className="btn btn--soft btn--sm"
                  onClick={() => reveal(card.atomId)}
                >
                  Pokaż
                </button>
              </div>
            ) : (
              <div className="stack-md">
                {card.mnemonicCue ? (
                  <div className="microstep-box">
                    <p className="microstep-label">Skojarzenie</p>
                    <p style={{ margin: 0 }}>{card.mnemonicCue}</p>
                  </div>
                ) : null}

                <p className="muted-text">{card.normalizedContent}</p>

                <div className="row-wrap" role="group" aria-label={`Ocena ${card.title}`}>
                  {REVIEW_QUALITY_OPTIONS.map((opt) => (
                    <button
                      key={opt.quality}
                      type="button"
                      className="btn btn--sm"
                      disabled={isBusy}
                      onClick={() => void onRateReview(card.atomId, opt.quality)}
                    >
                      {opt.label}
                    </button>
                  ))}
                </div>
              </div>
            )}
          </article>
        );
      })}
    </div>
  );
}
