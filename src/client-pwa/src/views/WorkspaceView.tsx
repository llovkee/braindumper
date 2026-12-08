import { useCallback, useEffect, useState } from 'react';
import { NoticeBar } from '../components/NoticeBar';
import { RuleListPanel } from '../components/RuleListPanel';
import { TraitListPanel } from '../components/TraitListPanel';
import { VaultExplorer } from '../components/VaultExplorer';
import { apiClient, type ApiClient } from '../services/apiClient';
import type { AdaptationRuleDto, TraitOverrideState, UserProfileDto } from '../types/api';

export interface WorkspaceViewProps {
  api?: ApiClient;
  refreshToken?: number;
}

type WorkspaceSection = 'vault' | 'rules' | 'traits';

export function WorkspaceView({ api = apiClient, refreshToken = 0 }: WorkspaceViewProps) {
  const [section, setSection] = useState<WorkspaceSection>('vault');
  const [profile, setProfile] = useState<UserProfileDto | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const loadProfile = useCallback(async () => {
    setIsLoading(true);
    setErrorMessage(null);
    try {
      setProfile(await api.getProfile());
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd ładowania');
    } finally {
      setIsLoading(false);
    }
  }, [api]);

  useEffect(() => {
    void loadProfile();
  }, [loadProfile, refreshToken]);

  async function handleToggleRule(rule: AdaptationRuleDto): Promise<void> {
    setBusyId(rule.id);
    setErrorMessage(null);
    try {
      const updated = await api.setAdaptationRuleEnabled(rule.id, !rule.isEnabled);
      setProfile((prev) =>
        prev
          ? {
              ...prev,
              explicitRules: prev.explicitRules.map((item) =>
                item.id === updated.id ? updated : item,
              ),
            }
          : prev,
      );
      setNotice(updated.isEnabled ? 'Włączono regułę' : 'Wyłączono regułę');
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd zapisu');
    } finally {
      setBusyId(null);
    }
  }

  async function handleRollbackRule(ruleId: string, targetVersion: number): Promise<void> {
    setBusyId(ruleId);
    setErrorMessage(null);
    try {
      const updated = await api.rollbackAdaptationRule(ruleId, { targetVersion });
      setProfile((prev) =>
        prev
          ? {
              ...prev,
              explicitRules: prev.explicitRules.map((item) =>
                item.id === updated.id ? updated : item,
              ),
            }
          : prev,
      );
      setNotice(`Przywrócono v${targetVersion}`);
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd zapisu');
    } finally {
      setBusyId(null);
    }
  }

  async function handleTraitOverride(
    traitId: string,
    overrideState: TraitOverrideState,
  ): Promise<void> {
    setBusyId(traitId);
    setErrorMessage(null);
    try {
      const updated = await api.updateTraitOverride(traitId, { overrideState });
      setProfile((prev) =>
        prev
          ? {
              ...prev,
              inferredTraits: prev.inferredTraits.map((item) =>
                item.id === updated.id ? updated : item,
              ),
            }
          : prev,
      );
      setNotice('Zapisano');
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Błąd zapisu');
    } finally {
      setBusyId(null);
    }
  }

  return (
    <section className="stack-lg" aria-labelledby="workspace-heading">
      <h1 id="workspace-heading" className="section-heading">
        Baza
      </h1>

      <div className="subtabs" role="tablist" aria-label="Baza">
        <button
          type="button"
          role="tab"
          aria-selected={section === 'vault'}
          className={`btn btn--sm${section === 'vault' ? ' btn--primary' : ' btn--ghost'}`}
          onClick={() => setSection('vault')}
        >
          Notatki
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={section === 'rules'}
          className={`btn btn--sm${section === 'rules' ? ' btn--primary' : ' btn--ghost'}`}
          onClick={() => setSection('rules')}
        >
          Reguły ({profile?.explicitRules.length ?? 0})
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={section === 'traits'}
          className={`btn btn--sm${section === 'traits' ? ' btn--primary' : ' btn--ghost'}`}
          onClick={() => setSection('traits')}
        >
          Cechy ({profile?.inferredTraits.length ?? 0})
        </button>
      </div>

      {notice ? <NoticeBar tone="ok" message={notice} /> : null}
      {errorMessage ? <NoticeBar tone="warn" message={errorMessage} /> : null}

      {section === 'vault' ? <VaultExplorer api={api} /> : null}

      {section === 'rules' ? (
        <RuleListPanel
          rules={profile?.explicitRules ?? []}
          isLoading={isLoading}
          busyId={busyId}
          onToggleRule={handleToggleRule}
          onRollbackRule={handleRollbackRule}
        />
      ) : null}

      {section === 'traits' ? (
        <TraitListPanel
          traits={profile?.inferredTraits ?? []}
          isLoading={isLoading}
          busyId={busyId}
          onOverrideTrait={handleTraitOverride}
        />
      ) : null}
    </section>
  );
}
