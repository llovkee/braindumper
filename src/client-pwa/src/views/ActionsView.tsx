import { useCallback, useEffect, useState } from 'react';
import { ActionProposalCard } from '../components/ActionProposalCard';
import { AutonomyPolicyTable } from '../components/AutonomyPolicyTable';
import { StatusBanner } from '../components/StatusBanner';
import { apiClient, type ApiClient } from '../services/apiClient';
import type {
  ActionProposalDto,
  ActionType,
  AutonomyLevel,
  AutonomyPolicyDto,
} from '../types/api';
import {
  ACTION_TYPE_LABELS,
  AUTONOMY_LEVEL_LABELS,
  formatCalmDateTime,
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
      setErrorMessage(
        error instanceof Error ? error.message : 'Nie udało się wczytać propozycji akcji.',
      );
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
      setNotice('Zatwierdzono propozycję akcji.');
      await loadAll();
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Nie udało się zatwierdzić akcji.');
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
      setNotice('Odrzucono propozycję. System uwzględni to w profilu.');
      await loadAll();
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Nie udało się odrzucić akcji.');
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
      setNotice(
        `Zmieniono politykę „${ACTION_TYPE_LABELS[actionType]}” na: ${AUTONOMY_LEVEL_LABELS[level]}.`,
      );
    } catch (error) {
      setErrorMessage(
        error instanceof Error ? error.message : 'Nie udało się zaktualizować polityki.',
      );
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
      <div className="stack-sm">
        <h1 id="actions-heading" className="section-heading">
          Akcje i Meta-Reguły
        </h1>
        <p className="muted-text">
          Zatwierdzaj działania zewnętrzne i propozycje zmian reguł. Nic ważnego nie dzieje się bez
          Twojej kontroli.
        </p>
      </div>

      {notice ? <StatusBanner tone="calm" message={notice} /> : null}
      {errorMessage ? <StatusBanner tone="warm" message={errorMessage} /> : null}

      <div className="stack-md">
        <div className="row-between">
          <h2 className="sub-heading">Oczekujące na decyzję</h2>
          <span className="pill pill--warm">{pendingProposals.length}</span>
        </div>

        {isLoading && proposals.length === 0 ? (
          <div className="card card--subtle">
            <p className="muted-text">Wczytywanie propozycji…</p>
          </div>
        ) : null}

        {!isLoading && pendingProposals.length === 0 ? (
          <div className="card card--subtle">
            <p className="muted-text">Brak oczekujących propozycji akcji.</p>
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

      <AutonomyPolicyTable
        policies={policies}
        busyActionType={busyPolicyType}
        onUpdatePolicy={handlePolicyChange}
      />

      {resolvedProposals.length > 0 ? (
        <details className="card card--subtle">
          <summary className="sub-heading" style={{ cursor: 'pointer' }}>
            Historia decyzji ({resolvedProposals.length})
          </summary>
          <div className="stack-sm" style={{ marginTop: '0.85rem' }}>
            {resolvedProposals.slice(0, 12).map((item) => (
              <div key={item.id} className="row-between">
                <div className="stack-sm">
                  <span>{item.humanSummary}</span>
                  <span className="micro-text">
                    {ACTION_TYPE_LABELS[item.actionType]} · {formatCalmDateTime(item.createdAt)}
                  </span>
                </div>
                <span className="pill">{PROPOSAL_STATUS_LABELS[item.status]}</span>
              </div>
            ))}
          </div>
        </details>
      ) : null}
    </section>
  );
}
