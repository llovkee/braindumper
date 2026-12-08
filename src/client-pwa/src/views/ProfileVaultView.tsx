import { useCallback, useEffect, useState } from 'react';
import { RuleListPanel } from '../components/RuleListPanel';
import { StatusBanner } from '../components/StatusBanner';
import { TraitListPanel } from '../components/TraitListPanel';
import { VaultExplorer } from '../components/VaultExplorer';
import { apiClient, type ApiClient } from '../services/apiClient';
import type { AdaptationRuleDto, TraitOverrideState, UserProfileDto } from '../types/api';
import { ENERGY_LABELS, FOCUS_MODE_LABELS, TRAIT_OVERRIDE_LABELS } from '../utils/labels';

export interface ProfileVaultViewProps {
  api?: ApiClient;
  refreshToken?: number;
}

type ProfileSection = 'rules' | 'traits' | 'vault';

export function ProfileVaultView({ api = apiClient, refreshToken = 0 }: ProfileVaultViewProps) {
  const [section, setSection] = useState<ProfileSection>('rules');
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
      setErrorMessage(error instanceof Error ? error.message : 'Nie udało się pobrać profilu.');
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
      setNotice(
        updated.isEnabled
          ? `Włączono regułę „${updated.name}”.`
          : `Wyłączono regułę „${updated.name}”.`,
      );
    } catch (error) {
      setErrorMessage(
        error instanceof Error ? error.message : 'Nie udało się zmienić stanu reguły.',
      );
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
      setNotice(`Przywrócono wersję v${targetVersion} reguły „${updated.name}”.`);
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Nie udało się cofnąć wersji.');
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
      setNotice(`Zaktualizowano status wniosku: ${TRAIT_OVERRIDE_LABELS[overrideState]}.`);
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Nie udało się zapisać korekty.');
    } finally {
      setBusyId(null);
    }
  }

  return (
    <section className="stack-lg" aria-labelledby="profile-heading">
      <div className="row-between">
        <div className="stack-sm">
          <h1 id="profile-heading" className="section-heading">
            Profil i Vault
          </h1>
          <p className="muted-text">
            Pełna przejrzystość: Twoje jawne reguły, lokalne wnioski behawioralne oraz notatki
            Markdown.
          </p>
        </div>
        {profile ? (
          <span className="pill pill--accent">
            Stan: {ENERGY_LABELS[profile.currentState.energyLevel]} ·{' '}
            {FOCUS_MODE_LABELS[profile.currentState.focusMode]}
          </span>
        ) : null}
      </div>

      <div className="subtabs" role="tablist" aria-label="Sekcje Profilu i Vault">
        <button
          type="button"
          role="tab"
          aria-selected={section === 'rules'}
          className={`btn btn--sm${section === 'rules' ? ' btn--primary' : ''}`}
          onClick={() => setSection('rules')}
        >
          Reguły jawne ({profile?.explicitRules.length ?? 0})
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={section === 'traits'}
          className={`btn btn--sm${section === 'traits' ? ' btn--primary' : ''}`}
          onClick={() => setSection('traits')}
        >
          Wnioski behawioralne ({profile?.inferredTraits.length ?? 0})
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={section === 'vault'}
          className={`btn btn--sm${section === 'vault' ? ' btn--primary' : ''}`}
          onClick={() => setSection('vault')}
        >
          Vault Markdown
        </button>
      </div>

      {notice ? <StatusBanner tone="calm" message={notice} /> : null}
      {errorMessage ? <StatusBanner tone="warm" message={errorMessage} /> : null}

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

      {section === 'vault' ? <VaultExplorer api={api} /> : null}
    </section>
  );
}
