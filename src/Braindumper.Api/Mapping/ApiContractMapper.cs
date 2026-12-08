using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Api.Mapping;

internal static class ApiContractMapper
{
    public static CreateDumpResponse ToCreateDumpResponse(ThoughtDump dump, bool isDuplicate) =>
        new(dump.Id, dump.ClientGeneratedId, dump.Status, dump.CapturedAt, isDuplicate);

    public static DumpStatusResponse ToDumpStatusResponse(ThoughtDump dump, IReadOnlyList<ThoughtAtom> atoms) =>
        new(
            dump.Id,
            dump.ClientGeneratedId,
            dump.RawContent,
            dump.Status,
            dump.CapturedAt,
            dump.ProcessedAt,
            dump.RetryCount,
            dump.ErrorMessage,
            atoms.Select(ToDumpAtomSummary).ToList());

    public static SurfaceResponse ToSurfaceResponse(SurfacingPlan plan) =>
        new(
            plan.EffectiveEnergy,
            plan.FocusMode,
            plan.GeneratedAt,
            plan.FocusItems.Select(ToSurfacedItemDto).ToList(),
            plan.DueReviews.Select(ToReviewCardDto).ToList());

    public static AtomDetailDto ToAtomDetailDto(ThoughtAtom atom) =>
        new(
            atom.Id,
            atom.SourceDumpId,
            atom.Kind,
            atom.Title,
            atom.NormalizedContent,
            atom.Tags,
            ToCognitiveMetadataDto(atom.Metadata),
            atom.LifecycleState,
            atom.DeferCount,
            atom.HasChronicAvoidanceSignal,
            atom.SpacedRepetition is null ? null : ToSpacedRepetitionDto(atom.SpacedRepetition),
            atom.VaultLocation is null ? null : ToVaultLocationDto(atom.VaultLocation),
            atom.CreatedAt,
            atom.UpdatedAt);

    public static AtomActionResponse ToAtomActionResponse(ThoughtAtom atom) =>
        new(
            atom.Id,
            atom.LifecycleState,
            atom.DeferCount,
            atom.HasChronicAvoidanceSignal,
            atom.SpacedRepetition is null ? null : ToSpacedRepetitionDto(atom.SpacedRepetition),
            atom.UpdatedAt);

    public static ActionProposalDto ToActionProposalDto(ActionProposal proposal) =>
        new(
            proposal.Id,
            proposal.SourceAtomId,
            proposal.ActionType,
            proposal.EffectiveAutonomy,
            proposal.Status,
            proposal.PayloadJson,
            proposal.HumanSummary,
            proposal.DiffPreview,
            proposal.Reason,
            proposal.ExecutionResultJson,
            proposal.ErrorMessage,
            proposal.CreatedAt,
            proposal.ResolvedAt,
            proposal.ExecutedAt);

    public static AutonomyPolicyDto ToAutonomyPolicyDto(AutonomyPolicy policy) =>
        new(
            policy.ActionType,
            policy.Level,
            policy.ApprovalCount,
            policy.RejectionCount,
            policy.SuggestedUpgradeAvailable,
            policy.UpdatedAt);

    public static CognitiveStateDto ToCognitiveStateDto(CognitiveStateSnapshot state) =>
        new(
            state.EnergyLevel,
            state.OverloadScore,
            state.FocusMode,
            state.Source,
            state.IsOverwhelmed,
            state.UpdatedAt);

    public static AdaptationRuleDto ToAdaptationRuleDto(
        AdaptationRule rule,
        IReadOnlyList<AdaptationRuleVersion> versions) =>
        new(
            rule.Id,
            rule.Name,
            rule.TriggerDescription,
            rule.Instructions,
            rule.Version,
            rule.IsEnabled,
            rule.CreatedAt,
            rule.UpdatedAt,
            rule.ApprovedAt,
            versions.Select(ToAdaptationRuleVersionDto).ToList());

    public static BehavioralTraitDto ToBehavioralTraitDto(BehavioralTrait trait) =>
        new(
            trait.Id,
            trait.Key,
            trait.Value,
            trait.Confidence,
            trait.EvidenceSummary,
            trait.OverrideState,
            trait.UpdatedAt);

    public static UserProfileDto ToUserProfileDto(
        UserProfile profile,
        IReadOnlyDictionary<Guid, IReadOnlyList<AdaptationRuleVersion>> versionsByRuleId) =>
        new(
            ToCognitiveStateDto(profile.CurrentState),
            profile.ExplicitRules
                .Select(rule => ToAdaptationRuleDto(
                    rule,
                    versionsByRuleId.TryGetValue(rule.Id, out IReadOnlyList<AdaptationRuleVersion>? versions)
                        ? versions
                        : []))
                .ToList(),
            profile.InferredTraits.Select(ToBehavioralTraitDto).ToList(),
            profile.AutonomyPolicies.Select(ToAutonomyPolicyDto).ToList());

    public static VaultSearchResponse ToVaultSearchResponse(string query, IReadOnlyList<SemanticSearchMatch> matches) =>
        new(
            query,
            matches
                .Select(match => new VaultSearchHitDto(
                    match.AtomId,
                    match.Title,
                    match.Snippet,
                    match.VaultRelativePath,
                    match.CombinedScore))
                .ToList());

    public static VaultNoteResponse ToVaultNoteResponse(VaultNote note) =>
        new(note.RelativePath, note.Content, note.ContentHash, note.LastModifiedAt);

    public static VaultGraphResponse ToVaultGraphResponse(
        IReadOnlyList<ThoughtAtom> atoms,
        IReadOnlyList<AtomLink> links)
    {
        HashSet<Guid> nodeIds = atoms.Select(atom => atom.Id).ToHashSet();
        List<VaultGraphNodeDto> nodes = atoms
            .Select(atom => new VaultGraphNodeDto(
                atom.Id,
                atom.Title,
                atom.Kind,
                atom.LifecycleState,
                atom.VaultLocation?.RelativePath))
            .ToList();
        List<VaultGraphEdgeDto> edges = links
            .Where(link => nodeIds.Contains(link.SourceAtomId) && nodeIds.Contains(link.TargetAtomId))
            .Select(link => new VaultGraphEdgeDto(link.SourceAtomId, link.TargetAtomId, link.LinkType, link.Confidence))
            .ToList();

        return new VaultGraphResponse(nodes, edges);
    }

    private static DumpAtomSummaryDto ToDumpAtomSummary(ThoughtAtom atom) =>
        new(atom.Id, atom.Kind, atom.Title, atom.LifecycleState, atom.VaultLocation?.RelativePath);

    private static CognitiveMetadataDto ToCognitiveMetadataDto(CognitiveMetadata metadata) =>
        new(
            metadata.EmotionalValence,
            metadata.Arousal,
            metadata.ActivationFriction,
            metadata.RequiredEnergy,
            metadata.Urgency,
            metadata.DueAt,
            metadata.MicroStep,
            metadata.MnemonicCue,
            metadata.IsOverwhelmSignal);

    private static SpacedRepetitionDto ToSpacedRepetitionDto(SpacedRepetitionState sm2) =>
        new(sm2.EaseFactor, sm2.IntervalDays, sm2.Repetitions, sm2.NextReviewAt, sm2.LastReviewedAt);

    private static VaultLocationDto ToVaultLocationDto(VaultLocation location) =>
        new(location.RelativePath, location.AnchorId, location.ContentHash);

    private static SurfacedItemDto ToSurfacedItemDto(SurfacedItem item) =>
        new(ToAtomDetailDto(item.Atom), item.Score, item.Reason, item.ShowMicroStepOnly, item.SuggestGuiltFreeRelease);

    private static ReviewCardDto ToReviewCardDto(ThoughtAtom atom) =>
        new(
            atom.Id,
            atom.Title,
            atom.NormalizedContent,
            atom.Metadata.MnemonicCue,
            ToSpacedRepetitionDto(atom.SpacedRepetition ?? SpacedRepetitionState.CreateInitial(atom.CreatedAt)),
            atom.VaultLocation?.RelativePath);

    private static AdaptationRuleVersionDto ToAdaptationRuleVersionDto(AdaptationRuleVersion version) =>
        new(
            version.Id,
            version.RuleId,
            version.Version,
            version.Name,
            version.TriggerDescription,
            version.Instructions,
            version.ChangeSummary,
            version.CreatedAt,
            version.ApprovedByUser);
}
