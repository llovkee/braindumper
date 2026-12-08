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
  symbol: string;
}

export const ENERGY_OPTIONS: readonly EnergyOption[] = [
  { value: 'Overwhelmed', label: 'Przeciążenie', symbol: '◌' },
  { value: 'Low', label: 'Niska', symbol: '◔' },
  { value: 'Medium', label: 'Średnia', symbol: '◑' },
  { value: 'High', label: 'Wysoka', symbol: '●' },
] as const;

export const ENERGY_LABELS: Record<EnergyLevel, string> = {
  Overwhelmed: 'Przeciążenie',
  Low: 'Niska',
  Medium: 'Średnia',
  High: 'Wysoka',
};

export const FOCUS_MODE_LABELS: Record<FocusMode, string> = {
  Capture: 'Zrzut',
  DeepWork: 'Skupienie',
  LightTasks: 'Lekkie',
  Recovery: 'Odpoczynek',
  Review: 'Powtórki',
};

export const ATOM_KIND_LABELS: Record<AtomKind, string> = {
  Task: 'Zadanie',
  Knowledge: 'Wiedza',
  Idea: 'Pomysł',
  Problem: 'Problem',
  Reflection: 'Refleksja',
  Event: 'Wydarzenie',
  MetaRule: 'Reguła',
};

export const ACTION_TYPE_LABELS: Record<ActionType, string> = {
  CreateCalendarEvent: 'Kalendarz',
  SendNotification: 'Powiadomienie',
  RunLocalScript: 'Skrypt',
  CallWebhook: 'Webhook',
  UpsertAdaptationRule: 'Reguła',
};

export const AUTONOMY_LEVEL_LABELS: Record<AutonomyLevel, string> = {
  Auto: 'Auto',
  NotifyAfter: 'Auto + info',
  RequireApproval: 'Zatwierdź',
  Disabled: 'Wyłączone',
};

export const PROPOSAL_STATUS_LABELS: Record<ActionProposalStatus, string> = {
  PendingApproval: 'Oczekuje',
  Approved: 'Zatwierdzono',
  Executed: 'Wykonano',
  Rejected: 'Odrzucono',
  Failed: 'Błąd',
  RolledBack: 'Cofnięto',
};

export const TRAIT_KEY_LABELS: Record<string, string> = {
  PeakFocusHours: 'Godziny skupienia',
  EveningEnergyPattern: 'Energia wieczorem',
  AvoidedTopics: 'Odkładane tematy',
};

export const TRAIT_OVERRIDE_LABELS: Record<TraitOverrideState, string> = {
  Active: 'Aktywna',
  Pinned: 'Przypięta',
  Dismissed: 'Ukryta',
};

export const LINK_TYPE_LABELS: Record<AtomLinkType, string> = {
  RelatesTo: 'Powiązane',
  Blocks: 'Blokuje',
  Elaborates: 'Rozwija',
  DuplicateOf: 'Duplikat',
};

export const DUMP_STATUS_LABELS: Record<DumpStatus, string> = {
  Queued: 'Kolejka',
  Processing: 'Przetwarzanie',
  Processed: 'Gotowe',
  Failed: 'Błąd',
};

export const REVIEW_QUALITY_OPTIONS: readonly { quality: number; label: string }[] = [
  { quality: 1, label: '1 · Brak' },
  { quality: 2, label: '2 · Słabo' },
  { quality: 3, label: '3 · Trudno' },
  { quality: 4, label: '4 · Dobrze' },
  { quality: 5, label: '5 · Łatwo' },
] as const;

export function formatDateTime(isoString: string | null | undefined): string {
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
