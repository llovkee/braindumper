import type { DumpStatus } from '../types/api';
import { DUMP_STATUS_LABELS, formatCalmDateTime } from '../utils/labels';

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
    <div className="card card--subtle stack-sm">
      <h2 className="sub-heading">Ostatnie zrzuty</h2>
      {items.map((item) => (
        <div key={item.dumpId} className="row-between">
          <div className="stack-sm">
            <span>{item.preview}</span>
            <span className="micro-text">{formatCalmDateTime(item.capturedAt)}</span>
          </div>
          <span className="pill pill--accent">
            {DUMP_STATUS_LABELS[item.status]}
            {item.atomCount !== undefined ? ` · ${item.atomCount}` : ''}
          </span>
        </div>
      ))}
    </div>
  );
}
