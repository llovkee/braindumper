using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Braindumper.Application.Actions;

public sealed class ActionExecutionService : IActionExecutionService
{
    private readonly IActionPluginRegistry _pluginRegistry;
    private readonly IActionProposalRepository _proposalRepository;
    private readonly IRuleManagementService _ruleManagementService;
    private readonly IUserProfileRepository _profileRepository;
    private readonly IRealtimeEventPublisher _eventPublisher;
    private readonly IClock _clock;
    private readonly ILogger<ActionExecutionService> _logger;

    public ActionExecutionService(
        IActionPluginRegistry pluginRegistry,
        IActionProposalRepository proposalRepository,
        IRuleManagementService ruleManagementService,
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        ILogger<ActionExecutionService>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(pluginRegistry);
        ArgumentNullException.ThrowIfNull(proposalRepository);
        ArgumentNullException.ThrowIfNull(ruleManagementService);
        ArgumentNullException.ThrowIfNull(profileRepository);
        ArgumentNullException.ThrowIfNull(eventPublisher);
        ArgumentNullException.ThrowIfNull(clock);

        _pluginRegistry = pluginRegistry;
        _proposalRepository = proposalRepository;
        _ruleManagementService = ruleManagementService;
        _profileRepository = profileRepository;
        _eventPublisher = eventPublisher;
        _clock = clock;
        _logger = logger ?? NullLogger<ActionExecutionService>.Instance;
    }

    public async Task<Result<ActionProposal>> ApproveAndExecuteAsync(
        Guid proposalId,
        CancellationToken cancellationToken = default)
    {
        ActionProposal? proposal = await _proposalRepository.GetByIdAsync(proposalId, cancellationToken);
        if (proposal is null)
        {
            return Result<ActionProposal>.Failure(
                Error.NotFound("action_proposal.not_found", $"ActionProposal '{proposalId}' was not found."));
        }

        DateTimeOffset now = _clock.UtcNow;
        Result approveResult = proposal.Approve(now);
        if (approveResult.IsFailure)
        {
            return Result<ActionProposal>.Failure(approveResult.Error);
        }

        Result persistApproval = await _proposalRepository.UpdateAsync(proposal, cancellationToken);
        if (persistApproval.IsFailure)
        {
            return Result<ActionProposal>.Failure(persistApproval.Error);
        }

        await ActionExecutionAuditHelper.RecordPolicyDecisionAsync(_profileRepository, proposal, approved: true, now, cancellationToken);
        return await ExecuteApprovedAsync(proposal, notifyAfter: false, cancellationToken);
    }

    public async Task<Result<ActionProposal>> RejectAsync(
        Guid proposalId,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        ActionProposal? proposal = await _proposalRepository.GetByIdAsync(proposalId, cancellationToken);
        if (proposal is null)
        {
            return Result<ActionProposal>.Failure(
                Error.NotFound("action_proposal.not_found", $"ActionProposal '{proposalId}' was not found."));
        }

        DateTimeOffset now = _clock.UtcNow;
        Result rejectResult = proposal.Reject(now, reason);
        if (rejectResult.IsFailure)
        {
            return Result<ActionProposal>.Failure(rejectResult.Error);
        }

        Result updateResult = await _proposalRepository.UpdateAsync(proposal, cancellationToken);
        if (updateResult.IsFailure)
        {
            return Result<ActionProposal>.Failure(updateResult.Error);
        }

        await ActionExecutionAuditHelper.RecordPolicyDecisionAsync(_profileRepository, proposal, approved: false, now, cancellationToken);
        ActionsLog.ProposalRejected(_logger, proposal.Id, proposal.ActionType);
        await ActionExecutionAuditHelper.PublishActionUpdatedAsync(_eventPublisher, proposal, notifyAfter: false, now, cancellationToken);
        return Result<ActionProposal>.Success(proposal);
    }

    public async Task<Result<ActionProposal>> ExecuteApprovedAsync(
        ActionProposal proposal,
        bool notifyAfter = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        if (proposal.Status != ActionProposalStatus.Approved)
        {
            return Result<ActionProposal>.Failure(
                Error.Conflict("action_proposal.not_approved", "Proposal must be approved before execution."));
        }

        Result<string> executionResult = proposal.ActionType == ActionType.UpsertAdaptationRule
            ? await ExecuteRuleUpsertAsync(proposal, cancellationToken)
            : await ExecutePluginAsync(proposal, cancellationToken);

        DateTimeOffset now = _clock.UtcNow;
        if (executionResult.IsFailure)
        {
            return await FailProposalAsync(proposal, executionResult.Error, now, cancellationToken);
        }

        Result markResult = proposal.MarkExecuted(executionResult.Value, now);
        if (markResult.IsFailure)
        {
            return Result<ActionProposal>.Failure(markResult.Error);
        }

        Result updateResult = await _proposalRepository.UpdateAsync(proposal, cancellationToken);
        if (updateResult.IsFailure)
        {
            return Result<ActionProposal>.Failure(updateResult.Error);
        }

        ActionsLog.ProposalExecuted(_logger, proposal.Id, proposal.ActionType);
        await ActionExecutionAuditHelper.PublishActionUpdatedAsync(_eventPublisher, proposal, notifyAfter, now, cancellationToken);
        return Result<ActionProposal>.Success(proposal);
    }

    private async Task<Result<string>> ExecuteRuleUpsertAsync(
        ActionProposal proposal,
        CancellationToken cancellationToken)
    {
        Result<RuleUpsertRequest> parsed = ActionExecutionAuditHelper.DeserializeRuleRequest(proposal.PayloadJson);
        if (parsed.IsFailure)
        {
            return Result<string>.Failure(parsed.Error);
        }

        Result<AdaptationRule> applyResult = await _ruleManagementService.ApplyApprovedUpsertAsync(
            parsed.Value,
            cancellationToken);

        if (applyResult.IsFailure)
        {
            return Result<string>.Failure(applyResult.Error);
        }

        AdaptationRule rule = applyResult.Value;
        string outputJson = JsonSerializer.Serialize(new
        {
            ruleId = rule.Id,
            name = rule.Name,
            version = rule.Version,
            isEnabled = rule.IsEnabled
        });

        return Result<string>.Success(outputJson);
    }

    private async Task<Result<string>> ExecutePluginAsync(
        ActionProposal proposal,
        CancellationToken cancellationToken)
    {
        IActionPlugin? plugin = _pluginRegistry.GetPlugin(proposal.ActionType);
        if (plugin is null)
        {
            return Result<string>.Failure(
                Error.NotFound("action.plugin_missing", $"No plugin registered for action type '{proposal.ActionType}'."));
        }

        ActionValidationResult validation = await plugin.ValidateAsync(proposal, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<string>.Failure(
                Error.Validation("action.validation_failed", validation.ErrorMessage ?? "Action payload validation failed."));
        }

        Result<ActionExecutionResult> execResult = await plugin.ExecuteAsync(proposal, cancellationToken);
        if (execResult.IsFailure)
        {
            return Result<string>.Failure(execResult.Error);
        }

        if (!execResult.Value.Succeeded)
        {
            return Result<string>.Failure(
                Error.ExternalFailure("action.execution_unsuccessful", execResult.Value.Summary));
        }

        string outputJson = string.IsNullOrWhiteSpace(execResult.Value.OutputJson)
            ? JsonSerializer.Serialize(new { summary = execResult.Value.Summary })
            : execResult.Value.OutputJson;

        return Result<string>.Success(outputJson);
    }

    private async Task<Result<ActionProposal>> FailProposalAsync(
        ActionProposal proposal,
        Error error,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        proposal.MarkFailed(error.Message, now);
        await _proposalRepository.UpdateAsync(proposal, cancellationToken);
        ActionsLog.ProposalExecutionFailed(_logger, proposal.Id, proposal.ActionType, error.Code, error.Message);
        await ActionExecutionAuditHelper.PublishActionUpdatedAsync(_eventPublisher, proposal, notifyAfter: false, now, cancellationToken);
        return Result<ActionProposal>.Failure(error);
    }
}
