import { SSE_EVENT_TYPES, type SseEventEnvelope } from '../types/api';

export type SseConnectionState = 'connecting' | 'connected' | 'reconnecting' | 'closed';

export interface SseClientOptions {
  url?: string;
  initialRetryDelayMs?: number;
  maxRetryDelayMs?: number;
  onEvent: (event: SseEventEnvelope) => void;
  onStateChange?: (state: SseConnectionState) => void;
}

const KNOWN_EVENTS = Object.values(SSE_EVENT_TYPES);

function parseEnvelope(rawData: string, fallbackEventType: string): SseEventEnvelope | null {
  try {
    const parsed = JSON.parse(rawData) as Partial<SseEventEnvelope>;
    if (typeof parsed === 'object' && parsed !== null && 'eventType' in parsed) {
      return {
        eventType: String(parsed.eventType ?? fallbackEventType),
        occurredAt:
          typeof parsed.occurredAt === 'string'
            ? parsed.occurredAt
            : new Date().toISOString(),
        payload: parsed.payload ?? null,
      };
    }
    return {
      eventType: fallbackEventType,
      occurredAt: new Date().toISOString(),
      payload: parsed,
    };
  } catch {
    return null;
  }
}

export class SseClient {
  private readonly url: string;
  private readonly initialRetryDelayMs: number;
  private readonly maxRetryDelayMs: number;
  private readonly onEvent: (event: SseEventEnvelope) => void;
  private readonly onStateChange?: (state: SseConnectionState) => void;

  private source: EventSource | null = null;
  private retryTimer: ReturnType<typeof setTimeout> | null = null;
  private retryDelayMs: number;
  private isClosed = false;

  public constructor(options: SseClientOptions) {
    this.url = options.url ?? '/api/events';
    this.initialRetryDelayMs = options.initialRetryDelayMs ?? 1500;
    this.maxRetryDelayMs = options.maxRetryDelayMs ?? 30000;
    this.retryDelayMs = this.initialRetryDelayMs;
    this.onEvent = options.onEvent;
    this.onStateChange = options.onStateChange;
  }

  public start(): void {
    if (typeof EventSource === 'undefined') {
      this.onStateChange?.('closed');
      return;
    }
    this.isClosed = false;
    this.connect();
  }

  public stop(): void {
    this.isClosed = true;
    this.clearRetryTimer();
    this.closeSource();
    this.onStateChange?.('closed');
  }

  private connect(): void {
    if (this.isClosed) {
      return;
    }

    this.closeSource();
    this.onStateChange?.('connecting');

    const eventSource = new EventSource(this.url);
    this.source = eventSource;

    eventSource.onopen = () => {
      this.retryDelayMs = this.initialRetryDelayMs;
      this.onStateChange?.('connected');
    };

    const handleEvent = (fallbackType: string) => (event: MessageEvent<string>) => {
      const envelope = parseEnvelope(event.data, fallbackType);
      if (envelope) {
        this.onEvent(envelope);
      }
    };

    eventSource.onmessage = handleEvent('message');
    for (const eventName of KNOWN_EVENTS) {
      eventSource.addEventListener(eventName, handleEvent(eventName) as EventListener);
    }

    eventSource.onerror = () => {
      this.closeSource();
      if (this.isClosed) {
        return;
      }
      this.onStateChange?.('reconnecting');
      this.scheduleReconnect();
    };
  }

  private scheduleReconnect(): void {
    this.clearRetryTimer();
    const delay = this.retryDelayMs;
    this.retryDelayMs = Math.min(this.retryDelayMs * 2, this.maxRetryDelayMs);
    this.retryTimer = setTimeout(() => {
      this.connect();
    }, delay);
  }

  private clearRetryTimer(): void {
    if (this.retryTimer !== null) {
      clearTimeout(this.retryTimer);
      this.retryTimer = null;
    }
  }

  private closeSource(): void {
    if (this.source) {
      this.source.close();
      this.source = null;
    }
  }
}
