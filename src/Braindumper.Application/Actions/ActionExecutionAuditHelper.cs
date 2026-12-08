using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;

namespace Braindumper.Application.Actions;

internal static class ActionExecutionAuditHelper
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static async Task RecordPolicyDecisionAsync(
        IUserProfileRepository profileRepository,
        ActionProposal proposal,
        bool approved,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        AutonomyPolicy policy = await profileRepository.GetAutonomyPolicyAsync(proposal.ActionType, cancellationToken);
        AutonomyPolicy updated = approved ? policy.RecordApproval(now) : policy.RecordRejection(now);
        await profileRepository.UpsertAutonomyPolicyAsync(updated, cancellationToken);

        BehavioralEventType eventType = approved
            ? BehavioralEventType.ActionApproved
            : BehavioralEventType.ActionRejected;
        string payloadJson = JsonSerializer.Serialize(new
        {
            actionType = proposal.ActionType.ToString(),
            status = proposal.Status.ToString()
        });

        Result<BehavioralEvent> eventResult = BehavioralEvent.Create(eventType, now, proposal.Id, payloadJson);
        if (eventResult.IsSuccess)
        {
            await profileRepository.AppendEventAsync(eventResult.Value, cancellationToken);
        }
    }

    public static Task PublishActionUpdatedAsync(
        IRealtimeEventPublisher eventPublisher,
        ActionProposal proposal,
        bool notifyAfter,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        RealtimeEvent realtimeEvent = new(
            SseEventTypes.ActionUpdated,
            now,
            new
            {
                proposalId = proposal.Id,
                actionType = proposal.ActionType.ToString(),
                status = proposal.Status.ToString(),
                humanSummary = proposal.HumanSummary,
                notifyAfter,
                errorMessage = proposal.ErrorMessage
            });

        return eventPublisher.PublishAsync(realtimeEvent, cancellationToken);
    }

    public static Result<RuleUpsertRequest> DeserializeRuleRequest(string payloadJson)
    {
        try
        {
            RuleUpsertRequest? request = JsonSerializer.Deserialize<RuleUpsertRequest>(payloadJson, JsonOptions);
            return request is null
                ? Result<RuleUpsertRequest>.Failure(Error.Validation("rule_upsert.empty_payload", "Rule upsert payload cannot be empty."))
                : Result<RuleUpsertRequest>.Success(request);
        }
        catch (JsonException ex)
        {
            return Result<RuleUpsertRequest>.Failure(
                Error.Validation("rule_upsert.invalid_json", $"Invalid rule upsert payload JSON: {ex.Message}"));
        }
    }
}
