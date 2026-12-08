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
      <div className="row-between">
        <h2 id="reviews-heading" className="sub-heading">
          Powtórki wiedzy (SM-2)
        </h2>
        <span className="pill pill--violet">{reviews.length} do przypomnienia</span>
      </div>

      {reviews.map((card) => {
        const isRevealed = Boolean(revealedIds[card.atomId]);
        const isBusy = busyAtomId === card.atomId;

        return (
          <article key={card.atomId} className="card stack-md">
            <div className="row-between">
              <h3 className="sub-heading">{card.title}</h3>
              <span className="pill">
                Interwał: {card.spacedRepetition.intervalDays} d · Powtórki:{' '}
                {card.spacedRepetition.repetitions}
              </span>
            </div>

            {!isRevealed ? (
              <div className="stack-sm">
                <p className="muted-text">
                  Spróbuj najpierw przypomnieć sobie odpowiedź z pamięci, a potem odsłoń podpowiedź.
                </p>
                <div>
                  <button
                    type="button"
                    className="btn btn--soft"
                    onClick={() => reveal(card.atomId)}
                  >
                    Pokaż mnemotechnikę i treść
                  </button>
                </div>
              </div>
            ) : (
              <div className="stack-md">
                {card.mnemonicCue ? (
                  <div className="microstep-box">
                    <p className="microstep-label">Mnemotechnika</p>
                    <p style={{ margin: 0 }}>{card.mnemonicCue}</p>
                  </div>
                ) : null}

                <p style={{ margin: 0 }}>{card.normalizedContent}</p>

                <div className="stack-sm">
                  <span className="micro-text">Jak łatwo było sobie przypomnieć? (1–5)</span>
                  <div className="row-wrap" role="group" aria-label={`Ocena powtórki ${card.title}`}>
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
              </div>
            )}
          </article>
        );
      })}
    </div>
  );
}
