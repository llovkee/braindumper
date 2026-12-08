import type {
  ActionProposalDto,
  ActionProposalStatus,
  ActionType,
  AdaptationRuleDto,
  ApproveActionRequest,
  AtomActionResponse,
  AutonomyPolicyDto,
  BehavioralTraitDto,
  CognitiveStateDto,
  CreateDumpRequest,
  CreateDumpResponse,
  DeferAtomRequest,
  DumpStatusResponse,
  EnergyLevel,
  PushSubscriptionRequest,
  PushSubscriptionResponse,
  RejectActionRequest,
  ReviewAtomRequest,
  RollbackRuleRequest,
  SurfaceResponse,
  ToggleRuleRequest,
  UpdateAutonomyPolicyRequest,
  UpdateCognitiveStateRequest,
  UpdateTraitOverrideRequest,
  UserProfileDto,
  VaultGraphResponse,
  VaultNoteResponse,
  VaultSearchResponse,
} from '../types/api';
import { createJsonRequester } from './httpTransport';

export { ApiError } from './httpTransport';

export interface ApiClient {
  createDump(request: CreateDumpRequest): Promise<CreateDumpResponse>;
  getDumpStatus(dumpId: string): Promise<DumpStatusResponse>;
  getSurface(energy?: EnergyLevel): Promise<SurfaceResponse>;
  completeAtom(atomId: string): Promise<AtomActionResponse>;
  deferAtom(atomId: string, request?: DeferAtomRequest): Promise<AtomActionResponse>;
  archiveAtom(atomId: string): Promise<AtomActionResponse>;
  reviewAtom(atomId: string, request: ReviewAtomRequest): Promise<AtomActionResponse>;
  getActions(status?: ActionProposalStatus): Promise<ActionProposalDto[]>;
  approveAction(actionId: string, request?: ApproveActionRequest): Promise<ActionProposalDto>;
  rejectAction(actionId: string, request?: RejectActionRequest): Promise<ActionProposalDto>;
  getAutonomyPolicies(): Promise<AutonomyPolicyDto[]>;
  updateAutonomyPolicy(
    actionType: ActionType,
    request: UpdateAutonomyPolicyRequest,
  ): Promise<AutonomyPolicyDto>;
  getProfile(): Promise<UserProfileDto>;
  updateCognitiveState(request: UpdateCognitiveStateRequest): Promise<CognitiveStateDto>;
  updateTraitOverride(
    traitId: string,
    request: UpdateTraitOverrideRequest,
  ): Promise<BehavioralTraitDto>;
  setAdaptationRuleEnabled(ruleId: string, isEnabled: boolean): Promise<AdaptationRuleDto>;
  rollbackAdaptationRule(
    ruleId: string,
    request: RollbackRuleRequest,
  ): Promise<AdaptationRuleDto>;
  searchVault(query: string): Promise<VaultSearchResponse>;
  getVaultNote(relativePath: string): Promise<VaultNoteResponse>;
  getVaultGraph(): Promise<VaultGraphResponse>;
  subscribePush(request: PushSubscriptionRequest): Promise<PushSubscriptionResponse>;
}

function encodeVaultPath(relativePath: string): string {
  return relativePath
    .split('/')
    .filter((segment) => segment.length > 0)
    .map((segment) => encodeURIComponent(segment))
    .join('/');
}

export function createApiClient(baseUrl = '', fetchImpl: typeof fetch = fetch): ApiClient {
  const requestJson = createJsonRequester(baseUrl, fetchImpl);

  return {
    createDump: (body) =>
      requestJson<CreateDumpResponse>('/api/dumps', {
        method: 'POST',
        body: JSON.stringify(body),
      }),

    getDumpStatus: (dumpId) =>
      requestJson<DumpStatusResponse>(`/api/dumps/${encodeURIComponent(dumpId)}`),

    getSurface: (energy) => {
      const query = energy ? `?energy=${encodeURIComponent(energy)}` : '';
      return requestJson<SurfaceResponse>(`/api/surface${query}`);
    },

    completeAtom: (atomId) =>
      requestJson<AtomActionResponse>(`/api/atoms/${encodeURIComponent(atomId)}/complete`, {
        method: 'POST',
      }),

    deferAtom: (atomId, body = {}) =>
      requestJson<AtomActionResponse>(`/api/atoms/${encodeURIComponent(atomId)}/defer`, {
        method: 'POST',
        body: JSON.stringify(body),
      }),

    archiveAtom: (atomId) =>
      requestJson<AtomActionResponse>(`/api/atoms/${encodeURIComponent(atomId)}/archive`, {
        method: 'POST',
      }),

    reviewAtom: (atomId, body) =>
      requestJson<AtomActionResponse>(`/api/atoms/${encodeURIComponent(atomId)}/review`, {
        method: 'POST',
        body: JSON.stringify(body),
      }),

    getActions: (status) => {
      const query = status ? `?status=${encodeURIComponent(status)}` : '';
      return requestJson<ActionProposalDto[]>(`/api/actions${query}`);
    },

    approveAction: (actionId, body = {}) =>
      requestJson<ActionProposalDto>(`/api/actions/${encodeURIComponent(actionId)}/approve`, {
        method: 'POST',
        body: JSON.stringify(body),
      }),

    rejectAction: (actionId, body = {}) =>
      requestJson<ActionProposalDto>(`/api/actions/${encodeURIComponent(actionId)}/reject`, {
        method: 'POST',
        body: JSON.stringify(body),
      }),

    getAutonomyPolicies: async () => {
      const profile = await requestJson<UserProfileDto>('/api/profile');
      return profile.autonomyPolicies;
    },

    updateAutonomyPolicy: (actionType, body) =>
      requestJson<AutonomyPolicyDto>(
        `/api/actions/policies/${encodeURIComponent(actionType)}`,
        {
          method: 'PUT',
          body: JSON.stringify(body),
        },
      ),

    getProfile: () => requestJson<UserProfileDto>('/api/profile'),

    updateCognitiveState: (body) =>
      requestJson<CognitiveStateDto>('/api/profile/state', {
        method: 'POST',
        body: JSON.stringify(body),
      }),

    updateTraitOverride: (traitId, body) =>
      requestJson<BehavioralTraitDto>(
        `/api/profile/traits/${encodeURIComponent(traitId)}`,
        {
          method: 'PUT',
          body: JSON.stringify(body),
        },
      ),

    setAdaptationRuleEnabled: (ruleId, isEnabled) => {
      const payload: ToggleRuleRequest = { isEnabled };
      return requestJson<AdaptationRuleDto>(
        `/api/profile/rules/${encodeURIComponent(ruleId)}/toggle`,
        {
          method: 'PUT',
          body: JSON.stringify(payload),
        },
      );
    },

    rollbackAdaptationRule: (ruleId, body) =>
      requestJson<AdaptationRuleDto>(
        `/api/profile/rules/${encodeURIComponent(ruleId)}/rollback`,
        {
          method: 'POST',
          body: JSON.stringify(body),
        },
      ),

    searchVault: (query) =>
      requestJson<VaultSearchResponse>(`/api/vault/search?q=${encodeURIComponent(query)}`),

    getVaultNote: (relativePath) =>
      requestJson<VaultNoteResponse>(`/api/vault/notes/${encodeVaultPath(relativePath)}`),

    getVaultGraph: () => requestJson<VaultGraphResponse>('/api/vault/graph'),

    subscribePush: (body) =>
      requestJson<PushSubscriptionResponse>('/api/push/subscribe', {
        method: 'POST',
        body: JSON.stringify(body),
      }),
  };
}

export const apiClient: ApiClient = createApiClient();
