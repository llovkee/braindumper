using Braindumper.Api.Infrastructure;
using Braindumper.Api.Mapping;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;

namespace Braindumper.Api.Endpoints;

internal static class ProfileEndpoints
{
    public static IEndpointRouteBuilder MapProfileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/api/profile");

        group.MapGet(string.Empty, GetProfileAsync);
        group.MapPost("/state", UpdateCognitiveStateAsync);
        group.MapPut("/traits/{id:guid}", UpdateTraitOverrideAsync);
        group.MapPost("/rules/{id:guid}/rollback", RollbackRuleAsync);
        group.MapPut("/rules/{id:guid}/toggle", ToggleRuleAsync);

        return endpoints;
    }

    private static async Task<IResult> GetProfileAsync(
        IUserProfileRepository profileRepository,
        CancellationToken cancellationToken)
    {
        UserProfile profile = await profileRepository.GetProfileAsync(cancellationToken);
        Dictionary<Guid, IReadOnlyList<AdaptationRuleVersion>> versionsByRuleId = new(profile.ExplicitRules.Count);

        foreach (AdaptationRule rule in profile.ExplicitRules)
        {
            versionsByRuleId[rule.Id] = await profileRepository.GetRuleVersionsAsync(rule.Id, cancellationToken);
        }

        return Results.Ok(ApiContractMapper.ToUserProfileDto(profile, versionsByRuleId));
    }

    private static async Task<IResult> UpdateCognitiveStateAsync(
        UpdateCognitiveStateRequest request,
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.UtcNow;
        double overloadScore = request.OverloadScore ?? ProfileEventRecorder.ResolveDefaultOverload(request.EnergyLevel);
        FocusMode focusMode = request.FocusMode ?? ProfileEventRecorder.ResolveDefaultFocusMode(request.EnergyLevel);

        Result<CognitiveStateSnapshot> created = CognitiveStateSnapshot.Create(
            request.EnergyLevel,
            overloadScore,
            focusMode,
            now,
            CognitiveStateSource.Explicit);
        if (created.IsFailure)
        {
            return ApiResultMapper.ToProblem(created.Error);
        }

        Result saved = await profileRepository.SaveCurrentStateAsync(created.Value, cancellationToken);
        if (saved.IsFailure)
        {
            return ApiResultMapper.ToProblem(saved.Error);
        }

        await ProfileEventRecorder.RecordStateReportedAsync(profileRepository, eventPublisher, created.Value, now, cancellationToken);
        return Results.Ok(ApiContractMapper.ToCognitiveStateDto(created.Value));
    }

    private static async Task<IResult> UpdateTraitOverrideAsync(
        Guid id,
        UpdateTraitOverrideRequest request,
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        CancellationToken cancellationToken)
    {
        BehavioralTrait? trait = await profileRepository.GetTraitByIdAsync(id, cancellationToken);
        if (trait is null)
        {
            return ApiResultMapper.ToProblem(
                Error.NotFound("behavioral_trait.not_found", $"Nie znaleziono cechy behawioralnej '{id}'."));
        }

        DateTimeOffset now = clock.UtcNow;
        Result overrideResult = trait.ApplyUserOverride(request.OverrideState, request.CustomValue, now);
        if (overrideResult.IsFailure)
        {
            return ApiResultMapper.ToProblem(overrideResult.Error);
        }

        Result saved = await profileRepository.UpsertTraitAsync(trait, cancellationToken);
        if (saved.IsFailure)
        {
            return ApiResultMapper.ToProblem(saved.Error);
        }

        await ProfileEventRecorder.RecordTraitOverriddenAsync(profileRepository, eventPublisher, trait, now, cancellationToken);
        return Results.Ok(ApiContractMapper.ToBehavioralTraitDto(trait));
    }

    private static async Task<IResult> RollbackRuleAsync(
        Guid id,
        RollbackRuleRequest request,
        IRuleManagementService ruleManagementService,
        IUserProfileRepository profileRepository,
        CancellationToken cancellationToken)
    {
        Result<AdaptationRule> rolledBack = await ruleManagementService.RollbackToVersionAsync(
            id,
            request.TargetVersion,
            cancellationToken);
        if (rolledBack.IsFailure)
        {
            return ApiResultMapper.ToProblem(rolledBack.Error);
        }

        IReadOnlyList<AdaptationRuleVersion> versions = await profileRepository.GetRuleVersionsAsync(
            rolledBack.Value.Id,
            cancellationToken);
        return Results.Ok(ApiContractMapper.ToAdaptationRuleDto(rolledBack.Value, versions));
    }

    private static async Task<IResult> ToggleRuleAsync(
        Guid id,
        ToggleRuleRequest? request,
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        CancellationToken cancellationToken)
    {
        AdaptationRule? rule = await profileRepository.GetRuleByIdAsync(id, cancellationToken);
        if (rule is null)
        {
            return ApiResultMapper.ToProblem(
                Error.NotFound("adaptation_rule.not_found", $"Nie znaleziono reguły adaptacyjnej '{id}'."));
        }

        bool targetEnabled = request?.IsEnabled ?? request?.Enabled ?? !rule.IsEnabled;
        if (rule.IsEnabled != targetEnabled)
        {
            Result persistToggle = await PersistRuleToggleAsync(rule, targetEnabled, profileRepository, eventPublisher, clock.UtcNow, cancellationToken);
            if (persistToggle.IsFailure)
            {
                return ApiResultMapper.ToProblem(persistToggle.Error);
            }
        }

        IReadOnlyList<AdaptationRuleVersion> versions = await profileRepository.GetRuleVersionsAsync(rule.Id, cancellationToken);
        return Results.Ok(ApiContractMapper.ToAdaptationRuleDto(rule, versions));
    }

    private static async Task<Result> PersistRuleToggleAsync(
        AdaptationRule rule,
        bool targetEnabled,
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        rule.SetEnabled(targetEnabled, now);
        string changeSummary = targetEnabled ? "Włączono regułę adaptacyjną" : "Wyłączono regułę adaptacyjną";
        Result<AdaptationRuleVersion> revision = rule.ApplyRevision(
            rule.Name,
            rule.TriggerDescription,
            rule.Instructions,
            changeSummary,
            now,
            approvedByUser: true);
        if (revision.IsFailure)
        {
            return Result.Failure(revision.Error);
        }

        Result saveResult = await profileRepository.SaveRuleWithVersionAsync(rule, revision.Value, cancellationToken);
        if (saveResult.IsFailure)
        {
            return saveResult;
        }

        await ProfileEventRecorder.PublishRuleToggledAsync(eventPublisher, rule, now, cancellationToken);
        return Result.Success();
    }
}
