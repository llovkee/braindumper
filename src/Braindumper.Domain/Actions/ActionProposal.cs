using Braindumper.Domain.Common;

namespace Braindumper.Domain.Actions;

public sealed class ActionProposal
{
    private ActionProposal(
        Guid id,
        Guid? sourceAtomId,
        ActionType actionType,
        AutonomyLevel effectiveAutonomy,
        ActionProposalStatus status,
        string payloadJson,
        string humanSummary,
        string? diffPreview,
        string reason,
        string? executionResultJson,
        string? errorMessage,
        DateTimeOffset createdAt,
        DateTimeOffset? resolvedAt,
        DateTimeOffset? executedAt)
    {
        Id = id;
        SourceAtomId = sourceAtomId;
        ActionType = actionType;
        EffectiveAutonomy = effectiveAutonomy;
        Status = status;
        PayloadJson = payloadJson;
        HumanSummary = humanSummary;
        DiffPreview = diffPreview;
        Reason = reason;
        ExecutionResultJson = executionResultJson;
        ErrorMessage = errorMessage;
        CreatedAt = createdAt;
        ResolvedAt = resolvedAt;
        ExecutedAt = executedAt;
    }

    public Guid Id { get; }

    public Guid? SourceAtomId { get; }

    public ActionType ActionType { get; }

    public AutonomyLevel EffectiveAutonomy { get; }

    public ActionProposalStatus Status { get; private set; }

    public string PayloadJson { get; }

    public string HumanSummary { get; }

    public string? DiffPreview { get; }

    public string Reason { get; }

    public string? ExecutionResultJson { get; private set; }

    public string? ErrorMessage { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public DateTimeOffset? ExecutedAt { get; private set; }

    public static Result<ActionProposal> Create(
        ActionType actionType,
        AutonomyLevel effectiveAutonomy,
        string payloadJson,
        string humanSummary,
        string reason,
        DateTimeOffset createdAt,
        Guid? sourceAtomId = null,
        string? diffPreview = null,
        Guid? id = null)
    {
        if (effectiveAutonomy == AutonomyLevel.Disabled)
        {
            return Result<ActionProposal>.Failure(
                Error.Forbidden("action_proposal.disabled", $"Action type {actionType} is disabled by autonomy policy."));
        }

        if (string.IsNullOrWhiteSpace(payloadJson) || string.IsNullOrWhiteSpace(humanSummary))
        {
            return Result<ActionProposal>.Failure(
                Error.Validation("action_proposal.invalid_payload", "ActionProposal requires non-empty payloadJson and humanSummary."));
        }

        ActionProposalStatus initialStatus = effectiveAutonomy == AutonomyLevel.RequireApproval
            ? ActionProposalStatus.PendingApproval
            : ActionProposalStatus.Approved;

        DateTimeOffset? resolvedAt = initialStatus == ActionProposalStatus.Approved ? createdAt : null;

        return Result<ActionProposal>.Success(new ActionProposal(
            id ?? Guid.NewGuid(),
            sourceAtomId,
            actionType,
            effectiveAutonomy,
            initialStatus,
            payloadJson.Trim(),
            humanSummary.Trim(),
            string.IsNullOrWhiteSpace(diffPreview) ? null : diffPreview,
            string.IsNullOrWhiteSpace(reason) ? "Proposed from thought context." : reason.Trim(),
            executionResultJson: null,
            errorMessage: null,
            createdAt,
            resolvedAt,
            executedAt: null));
    }

    public static ActionProposal Rehydrate(
        Guid id,
        Guid? sourceAtomId,
        ActionType actionType,
        AutonomyLevel effectiveAutonomy,
        ActionProposalStatus status,
        string payloadJson,
        string humanSummary,
        string? diffPreview,
        string reason,
        string? executionResultJson,
        string? errorMessage,
        DateTimeOffset createdAt,
        DateTimeOffset? resolvedAt,
        DateTimeOffset? executedAt) =>
        new(
            id,
            sourceAtomId,
            actionType,
            effectiveAutonomy,
            status,
            payloadJson,
            humanSummary,
            diffPreview,
            reason,
            executionResultJson,
            errorMessage,
            createdAt,
            resolvedAt,
            executedAt);

    public Result Approve(DateTimeOffset now)
    {
        if (Status != ActionProposalStatus.PendingApproval)
        {
            return Result.Failure(
                Error.Conflict("action_proposal.not_pending", "Only pending proposals can be approved."));
        }

        Status = ActionProposalStatus.Approved;
        ResolvedAt = now;
        return Result.Success();
    }

    public Result Reject(DateTimeOffset now, string? rejectionReason = null)
    {
        if (Status != ActionProposalStatus.PendingApproval)
        {
            return Result.Failure(
                Error.Conflict("action_proposal.not_pending", "Only pending proposals can be rejected."));
        }

        Status = ActionProposalStatus.Rejected;
        ResolvedAt = now;
        ErrorMessage = string.IsNullOrWhiteSpace(rejectionReason) ? null : rejectionReason.Trim();
        return Result.Success();
    }

    public Result MarkExecuted(string? executionResultJson, DateTimeOffset now)
    {
        if (Status != ActionProposalStatus.Approved)
        {
            return Result.Failure(
                Error.Conflict("action_proposal.not_approved", "An action must be approved before execution."));
        }

        Status = ActionProposalStatus.Executed;
        ExecutionResultJson = executionResultJson;
        ErrorMessage = null;
        ExecutedAt = now;
        return Result.Success();
    }

    public Result MarkFailed(string errorMessage, DateTimeOffset now)
    {
        if (Status != ActionProposalStatus.Approved)
        {
            return Result.Failure(
                Error.Conflict("action_proposal.not_approved", "Only an approved action can transition to failed."));
        }

        Status = ActionProposalStatus.Failed;
        ErrorMessage = string.IsNullOrWhiteSpace(errorMessage) ? "Unknown execution error." : errorMessage.Trim();
        ExecutedAt = now;
        return Result.Success();
    }

    public Result MarkRolledBack(DateTimeOffset now)
    {
        if (Status != ActionProposalStatus.Executed)
        {
            return Result.Failure(
                Error.Conflict("action_proposal.not_executed", "Only executed actions can be rolled back."));
        }

        Status = ActionProposalStatus.RolledBack;
        ResolvedAt = now;
        return Result.Success();
    }
}
