import type { ActionProposalDto, AutonomyLevel } from '../types/api';
import { ACTION_TYPE_LABELS, formatDateTime } from '../utils/labels';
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
    <article className="panel stack-md">
      <div className="row-between">
        <span className="tag tag--accent">{ACTION_TYPE_LABELS[proposal.actionType]}</span>
        <span className="mono-text">{formatDateTime(proposal.createdAt)}</span>
      </div>

      <div className="stack-sm">
        <h3 className="sub-heading">{proposal.humanSummary}</h3>
        {proposal.reason ? <p className="muted-text">{proposal.reason}</p> : null}
      </div>

      {proposal.diffPreview ? <DiffPreview diff={proposal.diffPreview} /> : null}

      <details className="disclosure-inline">
        <summary className="disclosure-summary">Parametry</summary>
        <pre className="diff-block disclosure-body">{proposal.payloadJson}</pre>
      </details>

      <div className="stack-sm">
        <input
          type="text"
          className="text-input"
          aria-label="Powód odrzucenia"
          placeholder="Powód odrzucenia"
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
              Zawsze auto
            </button>
          ) : null}
          <button
            type="button"
            className="btn btn--sm btn--ghost"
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
