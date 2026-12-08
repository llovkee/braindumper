using Braindumper.Application.Abstractions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;

namespace Braindumper.Application.Adaptation;

internal static class RuleMutationHelper
{
    private const int MaxNameLength = 120;
    private const int MaxTriggerLength = 500;
    private const int MaxInstructionsLength = 4000;

    public static Result ValidateRequest(RuleUpsertRequest? request)
    {
        if (request is null)
        {
            return Result.Failure(Error.Validation("adaptation_rule.null_request", "RuleUpsertRequest cannot be null."));
        }

        if (string.IsNullOrWhiteSpace(request.Name)
            || string.IsNullOrWhiteSpace(request.TriggerDescription)
            || string.IsNullOrWhiteSpace(request.Instructions))
        {
            return Result.Failure(Error.Validation(
                "adaptation_rule.empty_fields",
                "AdaptationRule requires non-empty name, triggerDescription, and instructions."));
        }

        if (request.Name.Trim().Length > MaxNameLength
            || request.TriggerDescription.Trim().Length > MaxTriggerLength
            || request.Instructions.Trim().Length > MaxInstructionsLength)
        {
            return Result.Failure(Error.Validation(
                "adaptation_rule.field_too_long",
                "AdaptationRule fields exceed allowed length limits."));
        }

        return Result.Success();
    }

    public static RuleUpsertRequest NormalizeRequest(RuleUpsertRequest request, Guid? existingRuleId) =>
        new(
            Name: request.Name.Trim(),
            TriggerDescription: request.TriggerDescription.Trim(),
            Instructions: request.Instructions.Trim(),
            ChangeSummary: string.IsNullOrWhiteSpace(request.ChangeSummary)
                ? "Proposed adaptation rule update."
                : request.ChangeSummary.Trim(),
            ExistingRuleId: existingRuleId ?? request.ExistingRuleId);

    public static Result<(AdaptationRule Rule, AdaptationRuleVersion Version)> PrepareMutation(
        AdaptationRule? existing,
        RuleUpsertRequest request,
        DateTimeOffset now)
    {
        string summary = string.IsNullOrWhiteSpace(request.ChangeSummary) ? "Approved update" : request.ChangeSummary.Trim();

        if (existing is not null)
        {
            Result<AdaptationRuleVersion> revision = existing.ApplyRevision(
                request.Name,
                request.TriggerDescription,
                request.Instructions,
                summary,
                now,
                approvedByUser: true);

            return revision.IsFailure
                ? Result<(AdaptationRule, AdaptationRuleVersion)>.Failure(revision.Error)
                : Result<(AdaptationRule, AdaptationRuleVersion)>.Success((existing, revision.Value));
        }

        Result<AdaptationRule> created = AdaptationRule.Create(
            request.Name,
            request.TriggerDescription,
            request.Instructions,
            now,
            isEnabled: true,
            approvedAt: now);

        if (created.IsFailure)
        {
            return Result<(AdaptationRule, AdaptationRuleVersion)>.Failure(created.Error);
        }

        AdaptationRuleVersion initialVersion = created.Value.ToVersionSnapshot(summary, approvedByUser: true);
        return Result<(AdaptationRule, AdaptationRuleVersion)>.Success((created.Value, initialVersion));
    }
}
