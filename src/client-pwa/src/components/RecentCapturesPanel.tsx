import type { DumpStatus } from '../types/api';
import { DUMP_STATUS_LABELS, formatDateTime } from '../utils/labels';

export interface RecentCaptureItem {
  dumpId: string;
  preview: string;
  status: DumpStatus;
  capturedAt: string;
  atomCount?: number;
}

export interface RecentCapturesPanelProps {
  items: RecentCaptureItem[];
}

export function RecentCapturesPanel({ items }: RecentCapturesPanelProps) {
  if (items.length === 0) {
    return null;
  }

  return (
    <div className="panel--list">
      <h2 className="micro-text">Ostatnie</h2>
      {items.map((item) => (
        <div key={item.dumpId} className="list-row">
          <div className="stack-sm">
            <span>{item.preview}</span>
            <span className="mono-text">{formatDateTime(item.capturedAt)}</span>
          </div>
          <span className="tag tag--accent">
            {DUMP_STATUS_LABELS[item.status]}
            {item.atomCount !== undefined ? ` · ${item.atomCount}` : ''}
          </span>
        </div>
      ))}
    </div>
  );
}
