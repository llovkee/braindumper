import type { AdaptationRuleDto } from '../types/api';
import { formatCalmDateTime } from '../utils/labels';

export interface RuleListPanelProps {
  rules: AdaptationRuleDto[];
  isLoading: boolean;
  busyId: string | null;
  onToggleRule: (rule: AdaptationRuleDto) => Promise<void>;
  onRollbackRule: (ruleId: string, targetVersion: number) => Promise<void>;
}

export function RuleListPanel({
  rules,
  isLoading,
  busyId,
  onToggleRule,
  onRollbackRule,
}: RuleListPanelProps) {
  return (
    <div className="stack-md">
      {isLoading && rules.length === 0 ? <p className="muted-text">Wczytywanie reguł…</p> : null}

      {!isLoading && rules.length === 0 ? (
        <div className="card card--subtle">
          <p className="muted-text">
            Brak jawnych reguł. Możesz dodać regułę zwykłym zrzutem (np. „Zawsze zapisuj notatki ze
            spotkań w meetings/”).
          </p>
        </div>
      ) : null}

      {rules.map((rule) => {
        const isBusy = busyId === rule.id;
        return (
          <article key={rule.id} className="card stack-md">
            <div className="row-between">
              <div className="row-wrap">
                <h2 className="sub-heading">{rule.name}</h2>
                <span className="pill">v{rule.version}</span>
                <span className={`pill${rule.isEnabled ? ' pill--accent' : ''}`}>
                  {rule.isEnabled ? 'Aktywna' : 'Wyłączona'}
                </span>
              </div>
              <button
                type="button"
                className="btn btn--sm"
                disabled={isBusy}
                onClick={() => void onToggleRule(rule)}
              >
                {rule.isEnabled ? 'Wyłącz' : 'Włącz'}
              </button>
            </div>

            <div className="stack-sm">
              <p className="micro-text">
                <strong>Wyzwalacz:</strong> {rule.triggerDescription}
              </p>
              <p style={{ margin: 0 }}>{rule.instructions}</p>
            </div>

            {rule.versions.length > 0 ? (
              <details>
                <summary className="micro-text" style={{ cursor: 'pointer' }}>
                  Historia wersji i rollback ({rule.versions.length})
                </summary>
                <div className="stack-sm" style={{ marginTop: '0.65rem' }}>
                  {rule.versions.map((ver) => (
                    <div key={ver.id} className="row-between">
                      <div className="stack-sm">
                        <span>
                          <strong>v{ver.version}</strong> — {ver.changeSummary}
                        </span>
                        <span className="micro-text">{formatCalmDateTime(ver.createdAt)}</span>
                      </div>
                      {ver.version !== rule.version ? (
                        <button
                          type="button"
                          className="btn btn--sm btn--soft"
                          disabled={isBusy}
                          onClick={() => void onRollbackRule(rule.id, ver.version)}
                        >
                          Przywróć v{ver.version}
                        </button>
                      ) : (
                        <span className="pill pill--accent">Bieżąca</span>
                      )}
                    </div>
                  ))}
                </div>
              </details>
            ) : null}
          </article>
        );
      })}
    </div>
  );
}
