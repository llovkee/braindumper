import type { ReactNode } from 'react';

export type NoticeTone = 'ok' | 'warn' | 'neutral';

export interface NoticeBarProps {
  tone?: NoticeTone;
  message: string;
  action?: ReactNode;
}

export function NoticeBar({ tone = 'ok', message, action }: NoticeBarProps) {
  return (
    <div className={`notice-bar notice-bar--${tone}`} role="status" aria-live="polite">
      <span>{message}</span>
      {action ? <div>{action}</div> : null}
    </div>
  );
}
