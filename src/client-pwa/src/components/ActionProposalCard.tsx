import type { ActionProposalDto, AutonomyLevel } from '../types/api';
import {
  ACTION_TYPE_LABELS,
  formatCalmDateTime,
  PROPOSAL_STATUS_LABELS,
} from '../utils/labels';
import { DiffPreview } from './DiffPreview';

export interface ActionProposalCardProps {
  proposal: ActionProposalDto;
  isBusy: boolean;
  rejectNote: string;
  onRejectNoteChange: (proposalId: string, value: string) => void;
  onApprove: (proposalId: string, updatePolicyTo?: AutonomyLevel) => void | Promise<void>;
  onReject: (proposalId: string) => void | Promise<void>;
}

export function ActionProposalCard({
  proposal,
  isBusy,
  rejectNote,
  onRejectNoteChange,
  onApprove,
  onReject,
}: ActionProposalCardProps) {
  const isMetaRule = proposal.actionType === 'UpsertAdaptationRule';

  return (
    <article className="card stack-md">
      <div className="row-between">
        <div className="row-wrap">
          <span className="pill pill--accent">{ACTION_TYPE_LABELS[proposal.actionType]}</span>
          <span className="pill">{PROPOSAL_STATUS_LABELS[proposal.status]}</span>
        </div>
        <span className="micro-text">{formatCalmDateTime(proposal.createdAt)}</span>
      </div>

      <div className="stack-sm">
        <h3 className="sub-heading">{proposal.humanSummary}</h3>
        <p className="muted-text">
          <strong>Uzasadnienie:</strong> {proposal.reason}
        </p>
      </div>

      {proposal.diffPreview ? (
        <div className="stack-sm">
          <span className="micro-text">Podgląd zmian (diff reguły):</span>
          <DiffPreview diff={proposal.diffPreview} />
        </div>
      ) : null}

      <details>
        <summary className="micro-text" style={{ cursor: 'pointer' }}>
          Szczegóły techniczne (JSON)
        </summary>
        <pre className="diff-block" style={{ marginTop: '0.5rem' }}>
          {proposal.payloadJson}
        </pre>
      </details>

      <div className="stack-sm">
        <input
          type="text"
          className="text-input"
          placeholder="Opcjonalny powód przy odrzuceniu…"
          value={rejectNote}
          onChange={(event) => onRejectNoteChange(proposal.id, event.target.value)}
        />
        <div className="row-wrap">
          <button
            type="button"
            className="btn btn--primary btn--sm"
            disabled={isBusy}
            onClick={() => void onApprove(proposal.id)}
          >
            Zatwierdź
          </button>
          {!isMetaRule ? (
            <button
              type="button"
              className="btn btn--soft btn--sm"
              disabled={isBusy}
              onClick={() => void onApprove(proposal.id, 'Auto')}
            >
              Zatwierdź i ustaw „Automatycznie”
            </button>
          ) : null}
          <button
            type="button"
            className="btn btn--sm"
            disabled={isBusy}
            onClick={() => void onReject(proposal.id)}
          >
            Odrzuć
          </button>
        </div>
      </div>
    </article>
  );
}
