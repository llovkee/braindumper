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
  if (policies.length === 0) {
    return <p className="muted-text">Brak polityk</p>;
  }

  return (
    <div className="policy-table-wrap">
      <table className="policy-table">
        <thead>
          <tr>
            <th>Akcja</th>
            <th>Poziom</th>
            <th>Decyzje</th>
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
                  <div className="row-wrap">
                    <span>{ACTION_TYPE_LABELS[policy.actionType]}</span>
                    {policy.suggestedUpgradeAvailable && !isMetaRule ? (
                      <span className="tag tag--accent">5+ zatwierdzeń</span>
                    ) : null}
                  </div>
                </td>
                <td>
                  <select
                    className="select-input"
                    aria-label={ACTION_TYPE_LABELS[policy.actionType]}
                    value={policy.level}
                    disabled={isBusy}
                    onChange={(event) =>
                      void onUpdatePolicy(policy.actionType, event.target.value as AutonomyLevel)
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
                  <span className="mono-text">
                    +{policy.approvalCount} / -{policy.rejectionCount}
                  </span>
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
