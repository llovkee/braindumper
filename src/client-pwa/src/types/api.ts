// 1:1 TypeScript definitions matching Braindumper.Application.Contracts.ApiContracts (camelCase JSON)

export type EnergyLevel = 'Overwhelmed' | 'Low' | 'Medium' | 'High';

export type ActivationFriction = 'Low' | 'Medium' | 'High';

export type UrgencyLevel = 'None' | 'Soon' | 'Deadline';

export type AtomKind =
  | 'Task'
  | 'Knowledge'
  | 'Idea'
  | 'Problem'
  | 'Reflection'
  | 'Event'
  | 'MetaRule';

export type AtomLifecycleState = 'Active' | 'Completed' | 'Deferred' | 'Archived';

export type AtomLinkType = 'RelatesTo' | 'Blocks' | 'Elaborates' | 'DuplicateOf';

export type DumpStatus = 'Queued' | 'Processing' | 'Processed' | 'Failed';

export type FocusMode = 'Capture' | 'DeepWork' | 'LightTasks' | 'Recovery' | 'Review';

export type CognitiveStateSource = 'Inferred' | 'Explicit';

export type TraitOverrideState = 'Active' | 'Pinned' | 'Dismissed';

export type ActionType =
  | 'CreateCalendarEvent'
  | 'SendNotification'
  | 'RunLocalScript'
  | 'CallWebhook'
  | 'UpsertAdaptationRule';

export type AutonomyLevel = 'Auto' | 'NotifyAfter' | 'RequireApproval' | 'Disabled';

export type ActionProposalStatus =
  | 'PendingApproval'
  | 'Approved'
  | 'Executed'
  | 'Rejected'
  | 'Failed'
  | 'RolledBack';

export const SSE_EVENT_TYPES = {
  DumpQueued: 'dump.queued',
  DumpProcessed: 'dump.processed',
  DumpFailed: 'dump.failed',
  ActionProposed: 'action.proposed',
  ActionUpdated: 'action.updated',
  SurfaceRefreshed: 'surface.refreshed',
  ProfileUpdated: 'profile.updated',
} as const;

export type SseEventType = (typeof SSE_EVENT_TYPES)[keyof typeof SSE_EVENT_TYPES];

// --- /api/dumps ---

export interface CreateDumpRequest {
  rawContent: string;
  clientGeneratedId?: string | null;
  sourceChannel?: string | null;
  selfReportedEnergy?: EnergyLevel | null;
  capturedAt?: string | null;
}

export interface CreateDumpResponse {
  dumpId: string;
  clientGeneratedId: string | null;
  status: DumpStatus;
  capturedAt: string;
  isDuplicate: boolean;
}

export interface DumpAtomSummaryDto {
  id: string;
  kind: AtomKind;
  title: string;
  lifecycleState: AtomLifecycleState;
  vaultRelativePath: string | null;
}

export interface DumpStatusResponse {
  dumpId: string;
  clientGeneratedId: string | null;
  rawContent: string;
  status: DumpStatus;
  capturedAt: string;
  processedAt: string | null;
  retryCount: number;
  errorMessage: string | null;
  atoms: DumpAtomSummaryDto[];
}

// --- /api/surface & /api/atoms/* ---

export interface CognitiveMetadataDto {
  emotionalValence: number;
  arousal: number;
  activationFriction: ActivationFriction;
  requiredEnergy: EnergyLevel;
  urgency: UrgencyLevel;
  dueAt: string | null;
  microStep: string | null;
  mnemonicCue: string | null;
  isOverwhelmSignal: boolean;
}

export interface SpacedRepetitionDto {
  easeFactor: number;
  intervalDays: number;
  repetitions: number;
  nextReviewAt: string;
  lastReviewedAt: string | null;
}

export interface VaultLocationDto {
  relativePath: string;
  anchorId: string | null;
  contentHash: string | null;
}

export interface AtomDetailDto {
  id: string;
  sourceDumpId: string;
  kind: AtomKind;
  title: string;
  normalizedContent: string;
  tags: string[];
  metadata: CognitiveMetadataDto;
  lifecycleState: AtomLifecycleState;
  deferCount: number;
  hasChronicAvoidanceSignal: boolean;
  spacedRepetition: SpacedRepetitionDto | null;
  vaultLocation: VaultLocationDto | null;
  createdAt: string;
  updatedAt: string;
}

export interface SurfacedItemDto {
  atom: AtomDetailDto;
  score: number;
  reason: string;
  showMicroStepOnly: boolean;
  suggestGuiltFreeRelease: boolean;
}

export interface ReviewCardDto {
  atomId: string;
  title: string;
  normalizedContent: string;
  mnemonicCue: string | null;
  spacedRepetition: SpacedRepetitionDto;
  vaultRelativePath: string | null;
}

export interface SurfaceResponse {
  effectiveEnergy: EnergyLevel;
  focusMode: FocusMode;
  generatedAt: string;
  focusItems: SurfacedItemDto[];
  dueReviews: ReviewCardDto[];
}

export interface DeferAtomRequest {
  deferredUntil?: string | null;
}

export interface ReviewAtomRequest {
  quality: number;
}

export interface AtomActionResponse {
  atomId: string;
  lifecycleState: AtomLifecycleState;
  deferCount: number;
  hasChronicAvoidanceSignal: boolean;
  spacedRepetition: SpacedRepetitionDto | null;
  updatedAt: string;
}

// --- /api/actions/* ---

export interface ActionProposalDto {
  id: string;
  sourceAtomId: string | null;
  actionType: ActionType;
  effectiveAutonomy: AutonomyLevel;
  status: ActionProposalStatus;
  payloadJson: string;
  humanSummary: string;
  diffPreview: string | null;
  reason: string;
  executionResultJson: string | null;
  errorMessage: string | null;
  createdAt: string;
  resolvedAt: string | null;
  executedAt: string | null;
}

export interface ApproveActionRequest {
  updatePolicyTo?: AutonomyLevel | null;
}

export interface RejectActionRequest {
  reason?: string | null;
}

export interface UpdateAutonomyPolicyRequest {
  level: AutonomyLevel;
}

export interface AutonomyPolicyDto {
  actionType: ActionType;
  level: AutonomyLevel;
  approvalCount: number;
  rejectionCount: number;
  suggestedUpgradeAvailable: boolean;
  updatedAt: string;
}

// --- /api/profile/* ---

export interface CognitiveStateDto {
  energyLevel: EnergyLevel;
  overloadScore: number;
  focusMode: FocusMode;
  source: CognitiveStateSource;
  isOverwhelmed: boolean;
  updatedAt: string;
}

export interface AdaptationRuleVersionDto {
  id: string;
  ruleId: string;
  version: number;
  name: string;
  triggerDescription: string;
  instructions: string;
  changeSummary: string;
  createdAt: string;
  approvedByUser: boolean;
}

export interface AdaptationRuleDto {
  id: string;
  name: string;
  triggerDescription: string;
  instructions: string;
  version: number;
  isEnabled: boolean;
  createdAt: string;
  updatedAt: string;
  approvedAt: string | null;
  versions: AdaptationRuleVersionDto[];
}

export interface BehavioralTraitDto {
  id: string;
  key: string;
  value: string;
  confidence: number;
  evidenceSummary: string;
  overrideState: TraitOverrideState;
  updatedAt: string;
}

export interface UserProfileDto {
  currentState: CognitiveStateDto;
  explicitRules: AdaptationRuleDto[];
  inferredTraits: BehavioralTraitDto[];
  autonomyPolicies: AutonomyPolicyDto[];
}

export interface UpdateCognitiveStateRequest {
  energyLevel: EnergyLevel;
  overloadScore?: number | null;
  focusMode?: FocusMode | null;
}

export interface UpdateTraitOverrideRequest {
  overrideState: TraitOverrideState;
  customValue?: string | null;
}

export interface RollbackRuleRequest {
  targetVersion: number;
}

export interface ToggleRuleRequest {
  isEnabled?: boolean | null;
}

// --- /api/vault/* ---

export interface VaultSearchHitDto {
  atomId: string;
  title: string;
  snippet: string;
  vaultRelativePath: string | null;
  combinedScore: number;
}

export interface VaultSearchResponse {
  query: string;
  hits: VaultSearchHitDto[];
}

export interface VaultNoteResponse {
  relativePath: string;
  content: string;
  contentHash: string;
  lastModifiedAt: string;
}

export interface VaultGraphNodeDto {
  atomId: string;
  title: string;
  kind: AtomKind;
  lifecycleState: AtomLifecycleState;
  vaultRelativePath: string | null;
}

export interface VaultGraphEdgeDto {
  sourceAtomId: string;
  targetAtomId: string;
  linkType: AtomLinkType;
  confidence: number;
}

export interface VaultGraphResponse {
  nodes: VaultGraphNodeDto[];
  edges: VaultGraphEdgeDto[];
}

// --- /api/push/* & /api/events ---

export interface PushKeysDto {
  p256dh: string;
  auth: string;
}

export interface PushSubscriptionRequest {
  endpoint: string;
  keys: PushKeysDto;
  userAgent?: string | null;
}

export interface PushSubscriptionResponse {
  subscriptionId: string;
  endpoint: string;
  createdAt: string;
}

export interface HealthResponse {
  status: string;
  timestamp: string;
  database: string;
  defaultAiProvider: string;
}

export interface SseEventEnvelope<TPayload = unknown> {
  eventType: SseEventType | string;
  occurredAt: string;
  payload: TPayload;
}

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  errorCode?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}
