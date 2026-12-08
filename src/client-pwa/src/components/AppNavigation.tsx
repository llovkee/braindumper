export type AppTab = 'capture' | 'surface' | 'actions' | 'profile';

export interface AppNavigationProps {
  activeTab: AppTab;
  pendingActionsCount: number;
  onSelectTab: (tab: AppTab) => void;
  variant: 'desktop' | 'mobile';
}

const TABS: readonly { id: AppTab; label: string }[] = [
  { id: 'capture', label: 'Zrzut' },
  { id: 'surface', label: 'Teraz' },
  { id: 'actions', label: 'Akcje' },
  { id: 'profile', label: 'Profil' },
];

export function AppNavigation({
  activeTab,
  pendingActionsCount,
  onSelectTab,
  variant,
}: AppNavigationProps) {
  const navClass = variant === 'desktop' ? 'desktop-nav' : 'mobile-nav';

  return (
    <nav className={navClass} aria-label="Nawigacja główna">
      {TABS.map((tab) => {
        const isActive = activeTab === tab.id;
        return (
          <button
            key={tab.id}
            type="button"
            className={`nav-tab${isActive ? ' nav-tab--active' : ''}`}
            aria-current={isActive ? 'page' : undefined}
            onClick={() => onSelectTab(tab.id)}
          >
            <span>{tab.label}</span>
            {tab.id === 'actions' && pendingActionsCount > 0 ? (
              <span className="nav-badge" aria-label={`Oczekujące akcje: ${pendingActionsCount}`}>
                {pendingActionsCount}
              </span>
            ) : null}
          </button>
        );
      })}
    </nav>
  );
}
