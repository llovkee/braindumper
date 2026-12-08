import type { AdaptationRuleDto } from '../types/api';
import { formatDateTime } from '../utils/labels';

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
      {isLoading && rules.length === 0 ? <p className="muted-text">Ładowanie...</p> : null}

      {!isLoading && rules.length === 0 ? (
        <div className="panel--flat">
          <p className="muted-text">Brak reguł</p>
        </div>
      ) : null}

      {rules.map((rule) => {
        const isBusy = busyId === rule.id;
        return (
          <article key={rule.id} className="panel stack-md">
            <div className="row-between">
              <div className="row-wrap">
                <h2 className="sub-heading">{rule.name}</h2>
                <span className="tag mono-text">v{rule.version}</span>
                <span className={`tag${rule.isEnabled ? ' tag--accent' : ''}`}>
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
              <p className="micro-text">{rule.triggerDescription}</p>
              <p className="muted-text">{rule.instructions}</p>
            </div>

            {rule.versions.length > 0 ? (
              <details className="disclosure-inline">
                <summary className="disclosure-summary">Wersje ({rule.versions.length})</summary>
                <div className="stack-sm disclosure-body">
                  {rule.versions.map((ver) => (
                    <div key={ver.id} className="list-row">
                      <div className="stack-sm">
                        <span>
                          <span className="mono-text">v{ver.version}</span> · {ver.changeSummary}
                        </span>
                        <span className="mono-text">{formatDateTime(ver.createdAt)}</span>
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
                        <span className="tag tag--accent">Bieżąca</span>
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
