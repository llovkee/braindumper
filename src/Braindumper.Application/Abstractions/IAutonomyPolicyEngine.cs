using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;

namespace Braindumper.Application.Abstractions;

public sealed record AutonomyDecision(
    AutonomyLevel EffectiveLevel,
    bool ShouldExecuteImmediately,
    bool ShouldNotifyAfter,
    bool RequiresUserApproval);

public interface IAutonomyPolicyEngine
{
    Task<AutonomyDecision> EvaluateAsync(ActionType actionType, CancellationToken cancellationToken = default);

    Task<Result<ActionProposal>> ProposeAsync(
        ActionType actionType,
        string payloadJson,
        string humanSummary,
        string reason,
        Guid? sourceAtomId = null,
        string? diffPreview = null,
        CancellationToken cancellationToken = default);

    Task<Result<ActionProposal>> ApproveAndExecuteAsync(Guid proposalId, CancellationToken cancellationToken = default);

    Task<Result<ActionProposal>> RejectAsync(
        Guid proposalId,
        string? reason = null,
        CancellationToken cancellationToken = default);

    Task<Result<AutonomyPolicy>> UpdatePolicyLevelAsync(
        ActionType actionType,
        AutonomyLevel level,
        CancellationToken cancellationToken = default);
}
