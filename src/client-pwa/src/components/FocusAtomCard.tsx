import type { SurfacedItemDto } from '../types/api';
import { ATOM_KIND_LABELS, ENERGY_LABELS, formatCalmDateTime } from '../utils/labels';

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
    <article className="card stack-md">
      <div className="row-between">
        <div className="row-wrap">
          <span className="pill pill--accent">{ATOM_KIND_LABELS[atom.kind]}</span>
          <span className="pill">Energia: {ENERGY_LABELS[atom.metadata.requiredEnergy]}</span>
          {atom.metadata.dueAt ? (
            <span className="pill">Termin: {formatCalmDateTime(atom.metadata.dueAt)}</span>
          ) : null}
        </div>
      </div>

      <div className="stack-sm">
        <h2 className="sub-heading">{atom.title}</h2>
        {!showMicroOnly && atom.normalizedContent ? (
          <p className="muted-text">{atom.normalizedContent}</p>
        ) : null}
      </div>

      {microStep ? (
        <div className="microstep-box">
          <p className="microstep-label">2-minutowy mikrokrok</p>
          <p style={{ margin: 0 }}>{microStep}</p>
        </div>
      ) : showMicroOnly ? (
        <div className="microstep-box">
          <p className="microstep-label">Pierwszy drobny ruch</p>
          <p style={{ margin: 0 }}>
            Otwórz tylko jeden dokument lub zapisz jedno zdanie — tyle wystarczy na start.
          </p>
        </div>
      ) : null}

      {item.reason ? <p className="micro-text">Dlaczego teraz: {item.reason}</p> : null}

      {item.suggestGuiltFreeRelease || atom.hasChronicAvoidanceSignal ? (
        <div className="card card--warm stack-sm">
          <p className="micro-text" style={{ color: 'var(--text-primary)' }}>
            To zadanie wracało już kilka razy. Możesz zrobić sam mikrokrok albo świadomie je
            odpuścić bez poczucia winy.
          </p>
        </div>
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
          Odłóż łagodnie
        </button>
        <button
          type="button"
          className={`btn btn--sm${item.suggestGuiltFreeRelease ? ' btn--warm' : ' btn--ghost'}`}
          disabled={isBusy}
          onClick={() => void onAction(atom.id, 'archive')}
        >
          Odpuść bez winy
        </button>
      </div>
    </article>
  );
}
