import { useCallback, useEffect, useState } from 'react';
import { AppNavigation, type AppTab } from './components/AppNavigation';
import { ThemePicker } from './components/ThemePicker';
import { useTheme } from './hooks/useTheme';
import { apiClient, type ApiClient } from './services/apiClient';
import { offlineDumpQueue, type OfflineDumpQueue } from './services/offlineQueue';
import { SseClient, type SseConnectionState } from './services/sseClient';
import { SSE_EVENT_TYPES, type SseEventEnvelope } from './types/api';
import { ActionsView } from './views/ActionsView';
import { CaptureView, type RecentCaptureItem } from './views/CaptureView';
import { SurfaceView } from './views/SurfaceView';
import { WorkspaceView } from './views/WorkspaceView';

export interface AppProps {
  api?: ApiClient;
  queue?: OfflineDumpQueue;
  enableSse?: boolean;
}

interface DumpEventPayload {
  dumpId?: string;
  atomCount?: number;
}

export function App({
  api = apiClient,
  queue = offlineDumpQueue,
  enableSse = true,
}: AppProps) {
  const { theme, setTheme } = useTheme();
  const [activeTab, setActiveTab] = useState<AppTab>('capture');
  const [isOnline, setIsOnline] = useState<boolean>(() =>
    typeof navigator === 'undefined' ? true : navigator.onLine !== false,
  );
  const [sseState, setSseState] = useState<SseConnectionState>('closed');
  const [pendingActionsCount, setPendingActionsCount] = useState(0);
  const [recentCaptures, setRecentCaptures] = useState<RecentCaptureItem[]>([]);
  const [surfaceRefreshToken, setSurfaceRefreshToken] = useState(0);
  const [actionsRefreshToken, setActionsRefreshToken] = useState(0);
  const [workspaceRefreshToken, setWorkspaceRefreshToken] = useState(0);

  const handleSseEvent = useCallback((envelope: SseEventEnvelope) => {
    const payload = (envelope.payload ?? {}) as DumpEventPayload;
    switch (envelope.eventType) {
      case SSE_EVENT_TYPES.DumpProcessed:
        if (payload.dumpId) {
          setRecentCaptures((prev) =>
            prev.map((item) =>
              item.dumpId === payload.dumpId
                ? { ...item, status: 'Processed', atomCount: payload.atomCount }
                : item,
            ),
          );
        }
        setSurfaceRefreshToken((value) => value + 1);
        break;
      case SSE_EVENT_TYPES.DumpFailed:
        if (payload.dumpId) {
          setRecentCaptures((prev) =>
            prev.map((item) =>
              item.dumpId === payload.dumpId ? { ...item, status: 'Failed' } : item,
            ),
          );
        }
        break;
      case SSE_EVENT_TYPES.ActionProposed:
      case SSE_EVENT_TYPES.ActionUpdated:
        setActionsRefreshToken((value) => value + 1);
        break;
      case SSE_EVENT_TYPES.SurfaceRefreshed:
        setSurfaceRefreshToken((value) => value + 1);
        break;
      case SSE_EVENT_TYPES.ProfileUpdated:
        setWorkspaceRefreshToken((value) => value + 1);
        break;
      default:
        break;
    }
  }, []);

  useEffect(() => {
    const handleOnline = () => setIsOnline(true);
    const handleOffline = () => setIsOnline(false);
    window.addEventListener('online', handleOnline);
    window.addEventListener('offline', handleOffline);
    return () => {
      window.removeEventListener('online', handleOnline);
      window.removeEventListener('offline', handleOffline);
    };
  }, []);

  useEffect(() => {
    return queue.attachAutoSync((request) => api.createDump(request), {
      onFlush: (result) => {
        setRecentCaptures((prev) =>
          [
            ...result.responses.map((res) => ({
              dumpId: res.dumpId,
              preview: 'Kolejka offline',
              status: res.status,
              capturedAt: res.capturedAt,
            })),
            ...prev,
          ].slice(0, 6),
        );
      },
    });
  }, [api, queue]);

  useEffect(() => {
    if (!enableSse) {
      return undefined;
    }
    const client = new SseClient({
      url: '/api/events',
      onEvent: handleSseEvent,
      onStateChange: setSseState,
    });
    client.start();
    return () => client.stop();
  }, [enableSse, handleSseEvent]);

  useEffect(() => {
    void api
      .getActions('PendingApproval')
      .then((items) => setPendingActionsCount(items.length))
      .catch(() => undefined);
  }, [api, actionsRefreshToken]);

  const handleCaptured = useCallback((item: RecentCaptureItem) => {
    setRecentCaptures((prev) => [item, ...prev].slice(0, 6));
  }, []);

  return (
    <div className="app-shell">
      <aside className="app-sidebar">
        <div className="app-brand">
          <span className="app-brand-mark" aria-hidden="true">
            #
          </span>
          <span>braindumper</span>
        </div>

        <AppNavigation
          variant="desktop"
          activeTab={activeTab}
          pendingActionsCount={pendingActionsCount}
          onSelectTab={setActiveTab}
        />

        <div className="sidebar-footer">
          {!isOnline ? (
            <span className="conn-status conn-status--offline">
              <span className="conn-dot" aria-hidden="true" />
              Offline
            </span>
          ) : sseState === 'connected' ? (
            <span className="conn-status">
              <span className="conn-dot" aria-hidden="true" />
              Online
            </span>
          ) : null}

          <ThemePicker theme={theme} onChange={setTheme} />
        </div>
      </aside>

      <main className="app-main">
        {activeTab === 'capture' ? (
          <CaptureView
            api={api}
            queue={queue}
            isOnline={isOnline}
            recentCaptures={recentCaptures}
            onCaptured={handleCaptured}
          />
        ) : null}

        {activeTab === 'surface' ? (
          <SurfaceView api={api} refreshToken={surfaceRefreshToken} />
        ) : null}

        {activeTab === 'actions' ? (
          <ActionsView
            api={api}
            refreshToken={actionsRefreshToken}
            onPendingCountChange={setPendingActionsCount}
          />
        ) : null}

        {activeTab === 'workspace' ? (
          <WorkspaceView api={api} refreshToken={workspaceRefreshToken} />
        ) : null}
      </main>

      <AppNavigation
        variant="mobile"
        activeTab={activeTab}
        pendingActionsCount={pendingActionsCount}
        onSelectTab={setActiveTab}
      />
    </div>
  );
}
