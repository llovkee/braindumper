using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Braindumper.Application.Actions;

public sealed class AutonomyPolicyEngine : IAutonomyPolicyEngine
{
    private readonly IUserProfileRepository _profileRepository;
    private readonly IActionProposalRepository _proposalRepository;
    private readonly IActionExecutionService _executionService;
    private readonly IRealtimeEventPublisher _eventPublisher;
    private readonly IClock _clock;
    private readonly ILogger<AutonomyPolicyEngine> _logger;

    public AutonomyPolicyEngine(
        IUserProfileRepository profileRepository,
        IActionProposalRepository proposalRepository,
        IActionExecutionService executionService,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        ILogger<AutonomyPolicyEngine>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(profileRepository);
        ArgumentNullException.ThrowIfNull(proposalRepository);
        ArgumentNullException.ThrowIfNull(executionService);
        ArgumentNullException.ThrowIfNull(eventPublisher);
        ArgumentNullException.ThrowIfNull(clock);

        _profileRepository = profileRepository;
        _proposalRepository = proposalRepository;
        _executionService = executionService;
        _eventPublisher = eventPublisher;
        _clock = clock;
        _logger = logger ?? NullLogger<AutonomyPolicyEngine>.Instance;
    }

    public async Task<AutonomyDecision> EvaluateAsync(
        ActionType actionType,
        CancellationToken cancellationToken = default)
    {
        AutonomyPolicy policy = await _profileRepository.GetAutonomyPolicyAsync(actionType, cancellationToken);
        AutonomyLevel effectiveLevel = ResolveEffectiveLevel(actionType, policy.Level);

        return effectiveLevel switch
        {
            AutonomyLevel.Auto => new AutonomyDecision(effectiveLevel, true, false, false),
            AutonomyLevel.NotifyAfter => new AutonomyDecision(effectiveLevel, true, true, false),
            AutonomyLevel.RequireApproval => new AutonomyDecision(effectiveLevel, false, false, true),
            _ => new AutonomyDecision(AutonomyLevel.Disabled, false, false, false)
        };
    }

    public async Task<Result<ActionProposal>> ProposeAsync(
        ActionType actionType,
        string payloadJson,
        string humanSummary,
        string reason,
        Guid? sourceAtomId = null,
        string? diffPreview = null,
        CancellationToken cancellationToken = default)
    {
        AutonomyDecision decision = await EvaluateAsync(actionType, cancellationToken);
        DateTimeOffset now = _clock.UtcNow;

        Result<ActionProposal> created = ActionProposal.Create(
            actionType,
            decision.EffectiveLevel,
            payloadJson,
            humanSummary,
            reason,
            now,
            sourceAtomId,
            diffPreview);

        if (created.IsFailure)
        {
            return created;
        }

        ActionProposal proposal = created.Value;
        Result persistResult = await _proposalRepository.AddAsync(proposal, cancellationToken);
        if (persistResult.IsFailure)
        {
            return Result<ActionProposal>.Failure(persistResult.Error);
        }

        ActionsLog.ProposalCreated(_logger, proposal.Id, proposal.ActionType, proposal.EffectiveAutonomy, proposal.Status);

        if (decision.ShouldExecuteImmediately)
        {
            return await _executionService.ExecuteApprovedAsync(proposal, decision.ShouldNotifyAfter, cancellationToken);
        }

        await PublishActionProposedAsync(proposal, now, cancellationToken);
        return Result<ActionProposal>.Success(proposal);
    }

    public Task<Result<ActionProposal>> ApproveAndExecuteAsync(
        Guid proposalId,
        CancellationToken cancellationToken = default) =>
        _executionService.ApproveAndExecuteAsync(proposalId, cancellationToken);

    public Task<Result<ActionProposal>> RejectAsync(
        Guid proposalId,
        string? reason = null,
        CancellationToken cancellationToken = default) =>
        _executionService.RejectAsync(proposalId, reason, cancellationToken);

    public async Task<Result<AutonomyPolicy>> UpdatePolicyLevelAsync(
        ActionType actionType,
        AutonomyLevel level,
        CancellationToken cancellationToken = default)
    {
        if (actionType == ActionType.UpsertAdaptationRule
            && level is AutonomyLevel.Auto or AutonomyLevel.NotifyAfter)
        {
            return Result<AutonomyPolicy>.Failure(Error.Forbidden(
                "autonomy.meta_rule_requires_approval",
                "Zmiany reguł adaptacyjnych zawsze wymagają zatwierdzenia użytkownika i nie mogą być wykonywane automatycznie."));
        }

        DateTimeOffset now = _clock.UtcNow;
        AutonomyPolicy current = await _profileRepository.GetAutonomyPolicyAsync(actionType, cancellationToken);
        AutonomyPolicy updated = current.WithLevel(level, now);

        Result saveResult = await _profileRepository.UpsertAutonomyPolicyAsync(updated, cancellationToken);
        if (saveResult.IsFailure)
        {
            return Result<AutonomyPolicy>.Failure(saveResult.Error);
        }

        await _eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.ProfileUpdated,
                now,
                new { section = "autonomy_policy", actionType = actionType.ToString(), level = level.ToString() }),
            cancellationToken);

        return Result<AutonomyPolicy>.Success(updated);
    }

    private static AutonomyLevel ResolveEffectiveLevel(ActionType actionType, AutonomyLevel configuredLevel)
    {
        if (actionType == ActionType.UpsertAdaptationRule && configuredLevel != AutonomyLevel.Disabled)
        {
            return AutonomyLevel.RequireApproval;
        }

        return configuredLevel;
    }

    private Task PublishActionProposedAsync(
        ActionProposal proposal,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        RealtimeEvent realtimeEvent = new(
            SseEventTypes.ActionProposed,
            now,
            new
            {
                proposalId = proposal.Id,
                sourceAtomId = proposal.SourceAtomId,
                actionType = proposal.ActionType.ToString(),
                humanSummary = proposal.HumanSummary,
                diffPreview = proposal.DiffPreview,
                reason = proposal.Reason
            });

        return _eventPublisher.PublishAsync(realtimeEvent, cancellationToken);
    }
}
