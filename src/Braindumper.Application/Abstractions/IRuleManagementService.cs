using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;

namespace Braindumper.Application.Abstractions;

public sealed record RuleUpsertRequest(
    string Name,
    string TriggerDescription,
    string Instructions,
    string ChangeSummary,
    Guid? ExistingRuleId = null);

public interface IRuleManagementService
{
    Task<Result<ActionProposal>> ProposeUpsertAsync(
        RuleUpsertRequest request,
        Guid? sourceAtomId = null,
        CancellationToken cancellationToken = default);

    Task<Result<AdaptationRule>> ApplyApprovedUpsertAsync(
        RuleUpsertRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<AdaptationRule>> RollbackToVersionAsync(
        Guid ruleId,
        int targetVersion,
        CancellationToken cancellationToken = default);

    string BuildUnifiedDiffPreview(AdaptationRule? existingRule, RuleUpsertRequest proposed);
}
