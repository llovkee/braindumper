using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Contracts;

// --- /api/dumps ---

public sealed record CreateDumpRequest(
    string RawContent,
    string? ClientGeneratedId = null,
    string? SourceChannel = null,
    EnergyLevel? SelfReportedEnergy = null,
    DateTimeOffset? CapturedAt = null);

public sealed record CreateDumpResponse(
    Guid DumpId,
    string? ClientGeneratedId,
    DumpStatus Status,
    DateTimeOffset CapturedAt,
    bool IsDuplicate);

public sealed record DumpAtomSummaryDto(Guid Id, AtomKind Kind, string Title, AtomLifecycleState LifecycleState, string? VaultRelativePath);

public sealed record DumpStatusResponse(
    Guid DumpId,
    string? ClientGeneratedId,
    string RawContent,
    DumpStatus Status,
    DateTimeOffset CapturedAt,
    DateTimeOffset? ProcessedAt,
    int RetryCount,
    string? ErrorMessage,
    IReadOnlyList<DumpAtomSummaryDto> Atoms);

// --- /api/surface & /api/atoms/* ---

public sealed record CognitiveMetadataDto(
    double EmotionalValence,
    double Arousal,
    ActivationFriction ActivationFriction,
    EnergyLevel RequiredEnergy,
    UrgencyLevel Urgency,
    DateTimeOffset? DueAt,
    string? MicroStep,
    string? MnemonicCue,
    bool IsOverwhelmSignal);

public sealed record SpacedRepetitionDto(
    double EaseFactor,
    int IntervalDays,
    int Repetitions,
    DateTimeOffset NextReviewAt,
    DateTimeOffset? LastReviewedAt);

public sealed record VaultLocationDto(string RelativePath, string? AnchorId, string? ContentHash);

public sealed record AtomDetailDto(
    Guid Id,
    Guid SourceDumpId,
    AtomKind Kind,
    string Title,
    string NormalizedContent,
    IReadOnlyList<string> Tags,
    CognitiveMetadataDto Metadata,
    AtomLifecycleState LifecycleState,
    int DeferCount,
    bool HasChronicAvoidanceSignal,
    SpacedRepetitionDto? SpacedRepetition,
    VaultLocationDto? VaultLocation,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record SurfacedItemDto(AtomDetailDto Atom, double Score, string Reason, bool ShowMicroStepOnly, bool SuggestGuiltFreeRelease);

public sealed record ReviewCardDto(
    Guid AtomId,
    string Title,
    string NormalizedContent,
    string? MnemonicCue,
    SpacedRepetitionDto SpacedRepetition,
    string? VaultRelativePath);

public sealed record SurfaceResponse(
    EnergyLevel EffectiveEnergy,
    FocusMode FocusMode,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<SurfacedItemDto> FocusItems,
    IReadOnlyList<ReviewCardDto> DueReviews);

public sealed record DeferAtomRequest(DateTimeOffset? DeferredUntil = null);

public sealed record ReviewAtomRequest(int Quality);

public sealed record AtomActionResponse(
    Guid AtomId,
    AtomLifecycleState LifecycleState,
    int DeferCount,
    bool HasChronicAvoidanceSignal,
    SpacedRepetitionDto? SpacedRepetition,
    DateTimeOffset UpdatedAt);

// --- /api/actions/* ---

public sealed record ActionProposalDto(
    Guid Id,
    Guid? SourceAtomId,
    ActionType ActionType,
    AutonomyLevel EffectiveAutonomy,
    ActionProposalStatus Status,
    string PayloadJson,
    string HumanSummary,
    string? DiffPreview,
    string Reason,
    string? ExecutionResultJson,
    string? ErrorMessage,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt,
    DateTimeOffset? ExecutedAt);

public sealed record ApproveActionRequest(AutonomyLevel? UpdatePolicyTo = null);

public sealed record RejectActionRequest(string? Reason = null);

public sealed record UpdateAutonomyPolicyRequest(AutonomyLevel Level);

public sealed record AutonomyPolicyDto(
    ActionType ActionType,
    AutonomyLevel Level,
    int ApprovalCount,
    int RejectionCount,
    bool SuggestedUpgradeAvailable,
    DateTimeOffset UpdatedAt);

// --- /api/profile/* ---

public sealed record CognitiveStateDto(
    EnergyLevel EnergyLevel,
    double OverloadScore,
    FocusMode FocusMode,
    CognitiveStateSource Source,
    bool IsOverwhelmed,
    DateTimeOffset UpdatedAt);

public sealed record AdaptationRuleVersionDto(
    Guid Id,
    Guid RuleId,
    int Version,
    string Name,
    string TriggerDescription,
    string Instructions,
    string ChangeSummary,
    DateTimeOffset CreatedAt,
    bool ApprovedByUser);

public sealed record AdaptationRuleDto(
    Guid Id,
    string Name,
    string TriggerDescription,
    string Instructions,
    int Version,
    bool IsEnabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ApprovedAt,
    IReadOnlyList<AdaptationRuleVersionDto> Versions);

public sealed record BehavioralTraitDto(
    Guid Id,
    string Key,
    string Value,
    double Confidence,
    string EvidenceSummary,
    TraitOverrideState OverrideState,
    DateTimeOffset UpdatedAt);

public sealed record UserProfileDto(
    CognitiveStateDto CurrentState,
    IReadOnlyList<AdaptationRuleDto> ExplicitRules,
    IReadOnlyList<BehavioralTraitDto> InferredTraits,
    IReadOnlyList<AutonomyPolicyDto> AutonomyPolicies);

public sealed record UpdateCognitiveStateRequest(
    EnergyLevel EnergyLevel,
    double? OverloadScore = null,
    FocusMode? FocusMode = null);

public sealed record UpdateTraitOverrideRequest(
    TraitOverrideState OverrideState,
    string? CustomValue = null);

public sealed record RollbackRuleRequest(int TargetVersion);

public sealed record ToggleRuleRequest(bool? IsEnabled = null, bool? Enabled = null);

// --- /api/vault/* ---

public sealed record VaultSearchHitDto(Guid AtomId, string Title, string Snippet, string? VaultRelativePath, double CombinedScore);

public sealed record VaultSearchResponse(string Query, IReadOnlyList<VaultSearchHitDto> Hits);

public sealed record VaultNoteResponse(string RelativePath, string Content, string ContentHash, DateTimeOffset LastModifiedAt);

public sealed record VaultGraphNodeDto(Guid AtomId, string Title, AtomKind Kind, AtomLifecycleState LifecycleState, string? VaultRelativePath);

public sealed record VaultGraphEdgeDto(Guid SourceAtomId, Guid TargetAtomId, AtomLinkType LinkType, double Confidence);

public sealed record VaultGraphResponse(IReadOnlyList<VaultGraphNodeDto> Nodes, IReadOnlyList<VaultGraphEdgeDto> Edges);

// --- /api/push/* & /api/events ---

public sealed record PushKeysDto(string P256dh, string Auth);

public sealed record PushSubscriptionRequest(string Endpoint, PushKeysDto Keys, string? UserAgent = null);

public sealed record PushSubscriptionResponse(Guid SubscriptionId, string Endpoint, DateTimeOffset CreatedAt);

public sealed record HealthResponse(
    string Status,
    DateTimeOffset Timestamp,
    string Database,
    string DefaultAiProvider);

public sealed record SseEventEnvelope(string EventType, DateTimeOffset OccurredAt, object Payload);

public static class SseEventTypes
{
    public const string DumpQueued = "dump.queued";
    public const string DumpProcessed = "dump.processed";
    public const string DumpFailed = "dump.failed";
    public const string ActionProposed = "action.proposed";
    public const string ActionUpdated = "action.updated";
    public const string SurfaceRefreshed = "surface.refreshed";
    public const string ProfileUpdated = "profile.updated";
}
