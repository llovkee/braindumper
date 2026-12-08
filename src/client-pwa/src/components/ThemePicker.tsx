import { THEMES, type ThemeId } from '../hooks/useTheme';

export interface ThemePickerProps {
  theme: ThemeId;
  onChange: (id: ThemeId) => void;
}

export function ThemePicker({ theme, onChange }: ThemePickerProps) {
  return (
    <div className="theme-picker" role="group" aria-label="Motyw">
      {THEMES.map((item) => {
        const isActive = item.id === theme;
        return (
          <button
            key={item.id}
            type="button"
            className={`theme-swatch-btn${isActive ? ' theme-swatch-btn--active' : ''}`}
            aria-label={item.label}
            aria-pressed={isActive}
            title={item.label}
            onClick={() => onChange(item.id)}
          >
            <span
              className="theme-swatch-dot"
              aria-hidden="true"
              style={{ backgroundColor: item.swatch }}
            />
            <span className="theme-swatch-label">{item.label}</span>
          </button>
        );
      })}
    </div>
  );
}
