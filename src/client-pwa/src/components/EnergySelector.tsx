import type { EnergyLevel } from '../types/api';
import { ENERGY_OPTIONS } from '../utils/labels';

export interface EnergySelectorProps {
  value: EnergyLevel | null;
  onChange: (next: EnergyLevel | null) => void;
  allowClear?: boolean;
  label?: string;
}

export function EnergySelector({
  value,
  onChange,
  allowClear = false,
  label = 'Poziom energii',
}: EnergySelectorProps) {
  function handleClick(level: EnergyLevel): void {
    if (allowClear && value === level) {
      onChange(null);
      return;
    }
    onChange(level);
  }

  return (
    <div className="energy-chips" role="group" aria-label={label}>
      {ENERGY_OPTIONS.map((option) => {
        const isSelected = value === option.value;
        return (
          <button
            key={option.value}
            type="button"
            className={`energy-chip${isSelected ? ' energy-chip--selected' : ''}`}
            aria-pressed={isSelected}
            title={option.hint}
            onClick={() => handleClick(option.value)}
          >
            <span aria-hidden="true">{option.symbol}</span>
            <span>{option.label}</span>
          </button>
        );
      })}
    </div>
  );
}
