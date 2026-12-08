import type { SurfacedItemDto } from '../types/api';
import { ATOM_KIND_LABELS, ENERGY_LABELS, formatDateTime } from '../utils/labels';

export type AtomQuickAction = 'complete' | 'defer' | 'archive';

export interface FocusAtomCardProps {
  item: SurfacedItemDto;
  isOverwhelmed: boolean;
  isBusy: boolean;
  onAction: (atomId: string, action: AtomQuickAction) => void | Promise<void>;
}

export function FocusAtomCard({
  item,
  isOverwhelmed,
  isBusy,
  onAction,
}: FocusAtomCardProps) {
  const { atom } = item;
  const showMicroOnly = isOverwhelmed || item.showMicroStepOnly;
  const microStep = atom.metadata.microStep;

  return (
    <article className="panel stack-md">
      <div className="row-wrap">
        <span className="tag tag--accent">{ATOM_KIND_LABELS[atom.kind]}</span>
        <span className="tag">{ENERGY_LABELS[atom.metadata.requiredEnergy]}</span>
        {atom.metadata.dueAt ? (
          <span className="tag mono-text">{formatDateTime(atom.metadata.dueAt)}</span>
        ) : null}
        {atom.deferCount >= 3 ? (
          <span className="tag tag--warn">Odłożono {atom.deferCount}x</span>
        ) : null}
        {item.reason ? <span className="micro-text">{item.reason}</span> : null}
      </div>

      <div className="stack-sm">
        <h2 className="sub-heading">{atom.title}</h2>
        {!showMicroOnly && atom.normalizedContent ? (
          <p className="muted-text">{atom.normalizedContent}</p>
        ) : null}
      </div>

      {microStep ? (
        <div className="microstep-box">
          <p className="microstep-label">Mikrokrok</p>
          <p style={{ margin: 0 }}>{microStep}</p>
        </div>
      ) : null}

      {showMicroOnly && atom.normalizedContent ? (
        <details className="disclosure-inline">
          <summary className="disclosure-summary">Treść</summary>
          <p className="muted-text disclosure-body">{atom.normalizedContent}</p>
        </details>
      ) : null}

      <div className="row-wrap">
        <button
          type="button"
          className="btn btn--primary btn--sm"
          disabled={isBusy}
          onClick={() => void onAction(atom.id, 'complete')}
        >
          Zrobione
        </button>
        <button
          type="button"
          className="btn btn--sm"
          disabled={isBusy}
          onClick={() => void onAction(atom.id, 'defer')}
        >
          Odłóż
        </button>
        <button
          type="button"
          className="btn btn--sm btn--ghost"
          disabled={isBusy}
          onClick={() => void onAction(atom.id, 'archive')}
        >
          Archiwizuj
        </button>
      </div>
    </article>
  );
}
