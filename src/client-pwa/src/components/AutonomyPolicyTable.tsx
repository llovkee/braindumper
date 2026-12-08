import type { ActionType, AutonomyLevel, AutonomyPolicyDto } from '../types/api';
import { ACTION_TYPE_LABELS, AUTONOMY_LEVEL_LABELS } from '../utils/labels';

export interface AutonomyPolicyTableProps {
  policies: AutonomyPolicyDto[];
  busyActionType: ActionType | null;
  onUpdatePolicy: (actionType: ActionType, level: AutonomyLevel) => Promise<void>;
}

const ALL_LEVELS: readonly AutonomyLevel[] = [
  'RequireApproval',
  'NotifyAfter',
  'Auto',
  'Disabled',
];

const META_RULE_LEVELS: readonly AutonomyLevel[] = ['RequireApproval', 'Disabled'];

export function AutonomyPolicyTable({
  policies,
  busyActionType,
  onUpdatePolicy,
}: AutonomyPolicyTableProps) {
  return (
    <div className="card stack-md">
      <div className="stack-sm">
        <h2 className="sub-heading">Polityki autonomii</h2>
        <p className="muted-text">
          Decydujesz, które działania wymagają Twojej zgody. Zmiany reguł systemu zawsze chroni
          jawne zatwierdzenie.
        </p>
      </div>

      {policies.length === 0 ? (
        <p className="muted-text">Brak skonfigurowanych polityk autonomii.</p>
      ) : (
        <div className="policy-table-wrap">
          <table className="policy-table">
            <thead>
              <tr>
                <th>Typ akcji</th>
                <th>Polityka</th>
                <th>Historia decyzji</th>
              </tr>
            </thead>
            <tbody>
              {policies.map((policy) => {
                const isMetaRule = policy.actionType === 'UpsertAdaptationRule';
                const allowedLevels = isMetaRule ? META_RULE_LEVELS : ALL_LEVELS;
                const isBusy = busyActionType === policy.actionType;

                return (
                  <tr key={policy.actionType}>
                    <td>
                      <div className="stack-sm">
                        <strong>{ACTION_TYPE_LABELS[policy.actionType]}</strong>
                        {isMetaRule ? (
                          <span className="micro-text">
                            Chronione: wymaga zgody lub wyłączenia
                          </span>
                        ) : null}
                        {policy.suggestedUpgradeAvailable && !isMetaRule ? (
                          <span className="pill pill--accent">
                            Często zatwierdzane — możesz rozważyć większą autonomię
                          </span>
                        ) : null}
                      </div>
                    </td>
                    <td>
                      <select
                        className="select-input"
                        aria-label={`Polityka dla ${ACTION_TYPE_LABELS[policy.actionType]}`}
                        value={policy.level}
                        disabled={isBusy}
                        onChange={(event) =>
                          void onUpdatePolicy(
                            policy.actionType,
                            event.target.value as AutonomyLevel,
                          )
                        }
                      >
                        {allowedLevels.map((level) => (
                          <option key={level} value={level}>
                            {AUTONOMY_LEVEL_LABELS[level]}
                          </option>
                        ))}
                      </select>
                    </td>
                    <td>
                      <span className="micro-text">
                        Zatwierdzone: {policy.approvalCount} · Odrzucone: {policy.rejectionCount}
                      </span>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
