import type { ReactNode } from 'react';

export type StatusTone = 'calm' | 'warm' | 'neutral';

export interface StatusBannerProps {
  tone?: StatusTone;
  message: string;
  action?: ReactNode;
}

export function StatusBanner({ tone = 'calm', message, action }: StatusBannerProps) {
  return (
    <div className={`status-banner status-banner--${tone}`} role="status" aria-live="polite">
      <span>{message}</span>
      {action ? <div>{action}</div> : null}
    </div>
  );
}
