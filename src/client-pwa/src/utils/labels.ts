import type {
  ActionProposalStatus,
  ActionType,
  AtomKind,
  AtomLinkType,
  AutonomyLevel,
  DumpStatus,
  EnergyLevel,
  FocusMode,
  TraitOverrideState,
} from '../types/api';

export interface EnergyOption {
  value: EnergyLevel;
  label: string;
  hint: string;
  symbol: string;
}

export const ENERGY_OPTIONS: readonly EnergyOption[] = [
  {
    value: 'Overwhelmed',
    label: 'Przeciążenie',
    hint: 'Tylko jeden mały krok, bez presji',
    symbol: '◌',
  },
  {
    value: 'Low',
    label: 'Niska',
    hint: 'Lekkie, proste zadania',
    symbol: '◔',
  },
  {
    value: 'Medium',
    label: 'Średnia',
    hint: 'Stabilny rytm pracy',
    symbol: '◑',
  },
  {
    value: 'High',
    label: 'Wysoka',
    hint: 'Gotowość na głębokie skupienie',
    symbol: '●',
  },
] as const;

export const ENERGY_LABELS: Record<EnergyLevel, string> = {
  Overwhelmed: 'Przeciążenie',
  Low: 'Niska',
  Medium: 'Średnia',
  High: 'Wysoka',
};

export const FOCUS_MODE_LABELS: Record<FocusMode, string> = {
  Capture: 'Zbieranie',
  DeepWork: 'Głębokie skupienie',
  LightTasks: 'Lekkie zadania',
  Recovery: 'Regeneracja',
  Review: 'Powtórki',
};

export const ATOM_KIND_LABELS: Record<AtomKind, string> = {
  Task: 'Zadanie',
  Knowledge: 'Wiedza',
  Idea: 'Pomysł',
  Problem: 'Wyzwanie',
  Reflection: 'Refleksja',
  Event: 'Wydarzenie',
  MetaRule: 'Reguła',
};

export const ACTION_TYPE_LABELS: Record<ActionType, string> = {
  CreateCalendarEvent: 'Wydarzenie w kalendarzu',
  SendNotification: 'Powiadomienie',
  RunLocalScript: 'Skrypt lokalny',
  CallWebhook: 'Integracja Webhook',
  UpsertAdaptationRule: 'Zmiana reguły systemu',
};

export const AUTONOMY_LEVEL_LABELS: Record<AutonomyLevel, string> = {
  Auto: 'Automatycznie',
  NotifyAfter: 'Wykonaj i poinformuj',
  RequireApproval: 'Wymaga zgody',
  Disabled: 'Wyłączone',
};

export const PROPOSAL_STATUS_LABELS: Record<ActionProposalStatus, string> = {
  PendingApproval: 'Oczekuje na decyzję',
  Approved: 'Zatwierdzona',
  Executed: 'Wykonana',
  Rejected: 'Odrzucona',
  Failed: 'Nieudana',
  RolledBack: 'Cofnięta',
};

export const TRAIT_OVERRIDE_LABELS: Record<TraitOverrideState, string> = {
  Active: 'Aktywny',
  Pinned: 'Przypięty',
  Dismissed: 'Odrzucony',
};

export const LINK_TYPE_LABELS: Record<AtomLinkType, string> = {
  RelatesTo: 'Powiązane',
  Blocks: 'Blokuje',
  Elaborates: 'Rozwija',
  DuplicateOf: 'Podobne do',
};

export const DUMP_STATUS_LABELS: Record<DumpStatus, string> = {
  Queued: 'W kolejce',
  Processing: 'Porządkowanie',
  Processed: 'Uporządkowano',
  Failed: 'Wymaga ponowienia',
};

export const REVIEW_QUALITY_OPTIONS: readonly { quality: number; label: string }[] = [
  { quality: 1, label: '1 · Trudne' },
  { quality: 2, label: '2 · Śladowe' },
  { quality: 3, label: '3 · Z wysiłkiem' },
  { quality: 4, label: '4 · Dobrze' },
  { quality: 5, label: '5 · Swobodnie' },
] as const;

export function formatCalmDateTime(isoString: string | null | undefined): string {
  if (!isoString) {
    return '';
  }
  const date = new Date(isoString);
  if (Number.isNaN(date.getTime())) {
    return isoString;
  }
  return new Intl.DateTimeFormat('pl-PL', {
    day: 'numeric',
    month: 'short',
    hour: '2-digit',
    minute: '2-digit',
  }).format(date);
}
