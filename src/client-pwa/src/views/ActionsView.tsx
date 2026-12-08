import { useCallback, useEffect, useState } from 'react';
import { ActionProposalCard } from '../components/ActionProposalCard';
import { AutonomyPolicyTable } from '../components/AutonomyPolicyTable';
import { NoticeBar } from '../components/NoticeBar';
import { apiClient, type ApiClient } from '../services/apiClient';
import type {
  ActionProposalDto,
  ActionType,
  AutonomyLevel,
  AutonomyPolicyDto,
} from '../types/api';
import {
  ACTION_TYPE_LABELS,
  formatDateTime,
  PROPOSAL_STATUS_LABELS,
} from '../utils/labels';

export interface ActionsViewProps {
  api?: ApiClient;
  refreshToken?: number;
  onPendingCountChange?: (count: number) => void;
}

export function ActionsView({
  api = apiClient,
  refreshToken = 0,
  onPendingCountChange,
}: ActionsViewProps) {
  const [proposals, setProposals] = useState<ActionProposalDto[]>([]);
  const [policies, setPolicies] = useState<AutonomyPolicyDto[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [busyProposalId, setBusyProposalId] = useState<string | null>(null);
  const [busyPolicyType, setBusyPolicyType] = useState<ActionType | null>(null);
  const [rejectNotes, setRejectNotes] = useState<Record<string, string>>({});
  const [notice, setNotice] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const loadAll = useCallback(async () => {
    setIsLoading(true);
    setErrorMessage(null);
    try {
      const [actionsData, policiesData] = await Promise.all([
        api.getActions(),
        api.getAutonomyPolicies(),
      ]);
      setProposals(actionsData);
      setPolicies(policiesData);
      const pendingCount = actionsData.filter((item) => item.status === 'PendingApproval').length;
      onPendingCountChange?.(pendingCount);
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd ładowania');
    } finally {
      setIsLoading(false);
    }
  }, [api, onPendingCountChange]);

  useEffect(() => {
    void loadAll();
  }, [loadAll, refreshToken]);

  async function handleApprove(
    proposalId: string,
    updatePolicyTo?: AutonomyLevel,
  ): Promise<void> {
    setBusyProposalId(proposalId);
    setErrorMessage(null);
    try {
      await api.approveAction(proposalId, { updatePolicyTo: updatePolicyTo ?? null });
      setNotice('Zatwierdzono');
      await loadAll();
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd zapisu');
    } finally {
      setBusyProposalId(null);
    }
  }

  async function handleReject(proposalId: string): Promise<void> {
    setBusyProposalId(proposalId);
    setErrorMessage(null);
    try {
      const reason = rejectNotes[proposalId]?.trim() || null;
      await api.rejectAction(proposalId, { reason });
      setNotice('Odrzucono');
      await loadAll();
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd zapisu');
    } finally {
      setBusyProposalId(null);
    }
  }

  async function handlePolicyChange(actionType: ActionType, level: AutonomyLevel): Promise<void> {
    setBusyPolicyType(actionType);
    setErrorMessage(null);
    try {
      const updated = await api.updateAutonomyPolicy(actionType, { level });
      setPolicies((prev) =>
        prev.map((item) => (item.actionType === updated.actionType ? updated : item)),
      );
      setNotice('Zapisano politykę');
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd zapisu');
    } finally {
      setBusyPolicyType(null);
    }
  }

  function handleRejectNoteChange(proposalId: string, value: string): void {
    setRejectNotes((prev) => ({ ...prev, [proposalId]: value }));
  }

  const pendingProposals = proposals.filter((item) => item.status === 'PendingApproval');
  const resolvedProposals = proposals.filter((item) => item.status !== 'PendingApproval');

  return (
    <section className="stack-lg" aria-labelledby="actions-heading">
      <div className="row-between">
        <h1 id="actions-heading" className="section-heading">
          Akcje
        </h1>
        {pendingProposals.length > 0 ? (
          <span className="tag tag--warn">{pendingProposals.length}</span>
        ) : null}
      </div>

      {notice ? <NoticeBar tone="ok" message={notice} /> : null}
      {errorMessage ? <NoticeBar tone="warn" message={errorMessage} /> : null}

      <div className="stack-md">
        {isLoading && proposals.length === 0 ? (
          <div className="panel--flat">
            <p className="muted-text">Ładowanie...</p>
          </div>
        ) : null}

        {!isLoading && pendingProposals.length === 0 ? (
          <div className="panel--flat">
            <p className="muted-text">Brak propozycji</p>
          </div>
        ) : null}

        {pendingProposals.map((proposal) => (
          <ActionProposalCard
            key={proposal.id}
            proposal={proposal}
            isBusy={busyProposalId === proposal.id}
            rejectNote={rejectNotes[proposal.id] ?? ''}
            onRejectNoteChange={handleRejectNoteChange}
            onApprove={handleApprove}
            onReject={handleReject}
          />
        ))}
      </div>

      <details className="disclosure">
        <summary className="disclosure-summary">Polityki autonomii ({policies.length})</summary>
        <div className="disclosure-body">
          <AutonomyPolicyTable
            policies={policies}
            busyActionType={busyPolicyType}
            onUpdatePolicy={handlePolicyChange}
          />
        </div>
      </details>

      <details className="disclosure">
        <summary className="disclosure-summary">Historia ({resolvedProposals.length})</summary>
        <div className="disclosure-body">
          {resolvedProposals.length === 0 ? (
            <p className="muted-text">Brak historii</p>
          ) : (
            <div className="stack-sm">
              {resolvedProposals.slice(0, 12).map((item) => (
                <div key={item.id} className="list-row">
                  <div className="stack-sm">
                    <span>{item.humanSummary}</span>
                    <span className="mono-text">
                      {ACTION_TYPE_LABELS[item.actionType]} · {formatDateTime(item.createdAt)}
                    </span>
                  </div>
                  <span className="tag">{PROPOSAL_STATUS_LABELS[item.status]}</span>
                </div>
              ))}
            </div>
          )}
        </div>
      </details>
    </section>
  );
}
