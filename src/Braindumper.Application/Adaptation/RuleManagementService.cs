using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;

namespace Braindumper.Application.Adaptation;

public sealed class RuleManagementService : IRuleManagementService
{
    private readonly IUserProfileRepository _profileRepository;
    private readonly IActionProposalRepository _proposalRepository;
    private readonly IVaultFileSystem _vaultFileSystem;
    private readonly IRealtimeEventPublisher _eventPublisher;
    private readonly IClock _clock;

    public RuleManagementService(
        IUserProfileRepository profileRepository,
        IActionProposalRepository proposalRepository,
        IVaultFileSystem vaultFileSystem,
        IRealtimeEventPublisher eventPublisher,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(profileRepository);
        ArgumentNullException.ThrowIfNull(proposalRepository);
        ArgumentNullException.ThrowIfNull(vaultFileSystem);
        ArgumentNullException.ThrowIfNull(eventPublisher);
        ArgumentNullException.ThrowIfNull(clock);

        _profileRepository = profileRepository;
        _proposalRepository = proposalRepository;
        _vaultFileSystem = vaultFileSystem;
        _eventPublisher = eventPublisher;
        _clock = clock;
    }

    public async Task<Result<ActionProposal>> ProposeUpsertAsync(
        RuleUpsertRequest request,
        Guid? sourceAtomId = null,
        CancellationToken cancellationToken = default)
    {
        Result validation = AdaptationRuleValidator.ValidateRequest(request);
        if (validation.IsFailure)
        {
            return Result<ActionProposal>.Failure(validation.Error);
        }

        AutonomyPolicy policy = await _profileRepository.GetAutonomyPolicyAsync(
            ActionType.UpsertAdaptationRule,
            cancellationToken);
        AutonomyLevel effectiveAutonomy = policy.Level == AutonomyLevel.Disabled
            ? AutonomyLevel.Disabled
            : AutonomyLevel.RequireApproval;

        AdaptationRule? existing = await FindExistingRuleAsync(request, cancellationToken);
        RuleUpsertRequest normalized = AdaptationRuleValidator.NormalizeRequest(request, existing?.Id);
        string diffPreview = BuildUnifiedDiffPreview(existing, normalized);
        string summary = existing is null
            ? $"Nowa reguła: {normalized.Name}"
            : $"Aktualizacja reguły: {normalized.Name} (v{existing.Version} -> v{existing.Version + 1})";

        DateTimeOffset now = _clock.UtcNow;
        Result<ActionProposal> created = ActionProposal.Create(
            ActionType.UpsertAdaptationRule,
            effectiveAutonomy,
            JsonSerializer.Serialize(normalized),
            summary,
            normalized.ChangeSummary,
            now,
            sourceAtomId,
            diffPreview);

        if (created.IsFailure)
        {
            return created;
        }

        Result addResult = await _proposalRepository.AddAsync(created.Value, cancellationToken);
        if (addResult.IsFailure)
        {
            return Result<ActionProposal>.Failure(addResult.Error);
        }

        await PublishRuleProposedAsync(created.Value, now, cancellationToken);
        return created;
    }

    public async Task<Result<AdaptationRule>> ApplyApprovedUpsertAsync(
        RuleUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        Result validation = AdaptationRuleValidator.ValidateRequest(request);
        if (validation.IsFailure)
        {
            return Result<AdaptationRule>.Failure(validation.Error);
        }

        DateTimeOffset now = _clock.UtcNow;
        AdaptationRule? existing = await FindExistingRuleAsync(request, cancellationToken);
        Result<(AdaptationRule Rule, AdaptationRuleVersion Version)> prepared = AdaptationRuleValidator.PrepareMutation(existing, request, now);
        if (prepared.IsFailure)
        {
            return Result<AdaptationRule>.Failure(prepared.Error);
        }

        AdaptationRule rule = prepared.Value.Rule;
        Result saveResult = await _profileRepository.SaveRuleWithVersionAsync(rule, prepared.Value.Version, cancellationToken);
        if (saveResult.IsFailure)
        {
            return Result<AdaptationRule>.Failure(saveResult.Error);
        }

        Result exportResult = await ExportRuleToVaultAsync(rule, cancellationToken);
        if (exportResult.IsFailure)
        {
            return Result<AdaptationRule>.Failure(exportResult.Error);
        }

        await PublishProfileUpdatedAsync(rule, "rule_upserted", now, cancellationToken);
        return Result<AdaptationRule>.Success(rule);
    }

    public async Task<Result<AdaptationRule>> RollbackToVersionAsync(
        Guid ruleId,
        int targetVersion,
        CancellationToken cancellationToken = default)
    {
        if (ruleId == Guid.Empty || targetVersion < 1)
        {
            return Result<AdaptationRule>.Failure(
                Error.Validation("rule_rollback.invalid_arguments", "Wymagany poprawny identyfikator reguły i wersja docelowa >= 1."));
        }

        AdaptationRule? rule = await _profileRepository.GetRuleByIdAsync(ruleId, cancellationToken);
        if (rule is null)
        {
            return Result<AdaptationRule>.Failure(
                Error.NotFound("adaptation_rule.not_found", $"Nie znaleziono reguły adaptacyjnej '{ruleId}'."));
        }

        IReadOnlyList<AdaptationRuleVersion> versions = await _profileRepository.GetRuleVersionsAsync(ruleId, cancellationToken);
        AdaptationRuleVersion? targetSnapshot = versions.FirstOrDefault(v => v.Version == targetVersion);
        if (targetSnapshot is null)
        {
            return Result<AdaptationRule>.Failure(
                Error.NotFound("rule_version.not_found", $"Nie znaleziono wersji {targetVersion} dla reguły '{ruleId}'."));
        }

        DateTimeOffset now = _clock.UtcNow;
        Result<AdaptationRuleVersion> restored = rule.RestoreFromVersion(targetSnapshot, now);
        if (restored.IsFailure)
        {
            return Result<AdaptationRule>.Failure(restored.Error);
        }

        Result saveResult = await _profileRepository.SaveRuleWithVersionAsync(rule, restored.Value, cancellationToken);
        if (saveResult.IsFailure)
        {
            return Result<AdaptationRule>.Failure(saveResult.Error);
        }

        Result exportResult = await ExportRuleToVaultAsync(rule, cancellationToken);
        if (exportResult.IsFailure)
        {
            return Result<AdaptationRule>.Failure(exportResult.Error);
        }

        await AppendRollbackEventAsync(rule, targetVersion, now, cancellationToken);
        await PublishProfileUpdatedAsync(rule, "rule_rolled_back", now, cancellationToken);
        return Result<AdaptationRule>.Success(rule);
    }

    public string BuildUnifiedDiffPreview(AdaptationRule? existingRule, RuleUpsertRequest proposed) =>
        RuleExportFormatter.BuildUnifiedDiffPreview(existingRule, proposed);

    private async Task<AdaptationRule?> FindExistingRuleAsync(
        RuleUpsertRequest request,
        CancellationToken cancellationToken)
    {
        if (request.ExistingRuleId.HasValue && request.ExistingRuleId.Value != Guid.Empty)
        {
            AdaptationRule? byId = await _profileRepository.GetRuleByIdAsync(request.ExistingRuleId.Value, cancellationToken);
            if (byId is not null)
            {
                return byId;
            }
        }

        return await _profileRepository.GetRuleByNameAsync(request.Name.Trim(), cancellationToken);
    }

    private Task<Result> ExportRuleToVaultAsync(AdaptationRule rule, CancellationToken cancellationToken)
    {
        string fileName = RuleExportFormatter.BuildRuleFileName(rule);
        string markdown = RuleExportFormatter.FormatRuleMarkdown(rule);
        return _vaultFileSystem.WriteSystemRuleExportAsync(fileName, markdown, cancellationToken);
    }

    private async Task AppendRollbackEventAsync(
        AdaptationRule rule,
        int targetVersion,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        string payload = JsonSerializer.Serialize(new
        {
            ruleId = rule.Id,
            restoredFromVersion = targetVersion,
            newVersion = rule.Version
        });

        Result<BehavioralEvent> evt = BehavioralEvent.Create(BehavioralEventType.RuleRolledBack, now, rule.Id, payload);
        if (evt.IsSuccess)
        {
            await _profileRepository.AppendEventAsync(evt.Value, cancellationToken);
        }
    }

    private Task PublishRuleProposedAsync(ActionProposal proposal, DateTimeOffset now, CancellationToken cancellationToken) =>
        _eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.ActionProposed,
                now,
                new
                {
                    proposalId = proposal.Id,
                    sourceAtomId = proposal.SourceAtomId,
                    actionType = proposal.ActionType.ToString(),
                    humanSummary = proposal.HumanSummary,
                    diffPreview = proposal.DiffPreview
                }),
            cancellationToken);

    private Task PublishProfileUpdatedAsync(
        AdaptationRule rule,
        string changeKind,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        _eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.ProfileUpdated,
                now,
                new { section = "explicit_rules", changeKind, ruleId = rule.Id, version = rule.Version }),
            cancellationToken);
}
