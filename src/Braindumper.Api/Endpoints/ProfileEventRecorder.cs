using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Api.Endpoints;

internal static class ProfileEventRecorder
{
    public static double ResolveDefaultOverload(EnergyLevel energyLevel) =>
        energyLevel switch
        {
            EnergyLevel.Overwhelmed => 0.90,
            EnergyLevel.Low => 0.55,
            EnergyLevel.Medium => 0.30,
            EnergyLevel.High => 0.15,
            _ => 0.30
        };

    public static FocusMode ResolveDefaultFocusMode(EnergyLevel energyLevel) =>
        energyLevel switch
        {
            EnergyLevel.Overwhelmed => FocusMode.Recovery,
            EnergyLevel.Low => FocusMode.LightTasks,
            EnergyLevel.High => FocusMode.DeepWork,
            _ => FocusMode.Capture
        };

    public static async Task RecordStateReportedAsync(
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        CognitiveStateSnapshot state,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        string payloadJson = JsonSerializer.Serialize(new
        {
            energyLevel = state.EnergyLevel.ToString(),
            overloadScore = state.OverloadScore,
            focusMode = state.FocusMode.ToString()
        });

        Result<BehavioralEvent> evt = BehavioralEvent.Create(BehavioralEventType.StateReported, now, payloadJson: payloadJson);
        if (evt.IsSuccess)
        {
            await profileRepository.AppendEventAsync(evt.Value, cancellationToken);
        }

        await eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.ProfileUpdated,
                now,
                new { section = "cognitive_state", energyLevel = state.EnergyLevel.ToString(), focusMode = state.FocusMode.ToString() }),
            cancellationToken);

        await eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.SurfaceRefreshed,
                now,
                new { reason = "state_reported", energyLevel = state.EnergyLevel.ToString() }),
            cancellationToken);
    }

    public static async Task RecordTraitOverriddenAsync(
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        BehavioralTrait trait,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        string payloadJson = JsonSerializer.Serialize(new
        {
            traitKey = trait.Key,
            overrideState = trait.OverrideState.ToString(),
            value = trait.Value
        });

        Result<BehavioralEvent> evt = BehavioralEvent.Create(BehavioralEventType.TraitOverridden, now, trait.Id, payloadJson);
        if (evt.IsSuccess)
        {
            await profileRepository.AppendEventAsync(evt.Value, cancellationToken);
        }

        await eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.ProfileUpdated,
                now,
                new { section = "inferred_traits", traitId = trait.Id, overrideState = trait.OverrideState.ToString() }),
            cancellationToken);
    }

    public static Task PublishRuleToggledAsync(
        IRealtimeEventPublisher eventPublisher,
        AdaptationRule rule,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.ProfileUpdated,
                now,
                new { section = "explicit_rules", changeKind = "rule_toggled", ruleId = rule.Id, isEnabled = rule.IsEnabled }),
            cancellationToken);
}
