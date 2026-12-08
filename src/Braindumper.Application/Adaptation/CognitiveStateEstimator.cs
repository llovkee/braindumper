using System.Text.Json;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Adaptation;

public sealed class CognitiveStateEstimator : ICognitiveStateEstimator
{
    private static readonly TimeSpan ExplicitSignalHoldWindow = TimeSpan.FromHours(2);
    private static readonly TimeSpan VelocityWindow = TimeSpan.FromHours(1);

    public CognitiveStateSnapshot Estimate(CognitiveStateInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        double velocityLoad = ComputeVelocityLoad(input.RecentEvents, input.Now);
        double timeOfDayLoad = ComputeTimeOfDayLoad(input.Now);
        double emotionalLoad = ComputeEmotionalLoad(input.RecentAtomMetadata, input.RecentEvents, input.Now);

        double inferredOverload = Math.Clamp(0.15 + velocityLoad + timeOfDayLoad + emotionalLoad, 0.0, 1.0);

        if (input.ExplicitEnergySignal.HasValue)
        {
            return BuildExplicitSnapshot(input.ExplicitEnergySignal.Value, inferredOverload, input.Now);
        }

        if (HasRecentExplicitSignal(input.CurrentState, input.Now))
        {
            return BlendWithRecentExplicitState(input.CurrentState, inferredOverload, input.Now);
        }

        EnergyLevel energy = InferEnergyLevel(inferredOverload, input.Now);
        FocusMode focusMode = DeriveFocusMode(energy);
        return CognitiveStateSnapshot.Create(
            energy,
            Math.Round(inferredOverload, 3, MidpointRounding.AwayFromZero),
            focusMode,
            input.Now,
            CognitiveStateSource.Inferred).Value;
    }

    private static CognitiveStateSnapshot BuildExplicitSnapshot(
        EnergyLevel explicitEnergy,
        double inferredOverload,
        DateTimeOffset now)
    {
        double adjustedOverload = explicitEnergy switch
        {
            EnergyLevel.Overwhelmed => Math.Max(0.85, inferredOverload),
            EnergyLevel.Low => Math.Clamp(Math.Max(0.50, inferredOverload), 0.45, 0.74),
            EnergyLevel.Medium => Math.Clamp(inferredOverload, 0.15, 0.65),
            EnergyLevel.High => Math.Min(0.30, inferredOverload),
            _ => inferredOverload
        };

        return CognitiveStateSnapshot.Create(
            explicitEnergy,
            Math.Round(adjustedOverload, 3, MidpointRounding.AwayFromZero),
            DeriveFocusMode(explicitEnergy),
            now,
            CognitiveStateSource.Explicit).Value;
    }

    private static CognitiveStateSnapshot BlendWithRecentExplicitState(
        CognitiveStateSnapshot current,
        double inferredOverload,
        DateTimeOffset now)
    {
        double blendedOverload = Math.Clamp((current.OverloadScore * 0.65) + (inferredOverload * 0.35), 0.0, 1.0);
        EnergyLevel energy = blendedOverload >= 0.85 ? EnergyLevel.Overwhelmed : current.EnergyLevel;
        FocusMode focusMode = energy == EnergyLevel.Overwhelmed ? FocusMode.Recovery : current.FocusMode;

        return CognitiveStateSnapshot.Create(
            energy,
            Math.Round(blendedOverload, 3, MidpointRounding.AwayFromZero),
            focusMode,
            now,
            CognitiveStateSource.Inferred).Value;
    }

    private static bool HasRecentExplicitSignal(CognitiveStateSnapshot current, DateTimeOffset now) =>
        current.Source == CognitiveStateSource.Explicit
        && now >= current.UpdatedAt
        && (now - current.UpdatedAt) <= ExplicitSignalHoldWindow;

    private static double ComputeVelocityLoad(IReadOnlyList<BehavioralEvent> events, DateTimeOffset now)
    {
        DateTimeOffset windowStart = now - VelocityWindow;
        int recentDumpCount = events.Count(e =>
            e.EventType == BehavioralEventType.DumpCaptured
            && e.OccurredAt >= windowStart
            && e.OccurredAt <= now);

        return recentDumpCount switch
        {
            >= 6 => 0.35,
            >= 3 => 0.20,
            >= 1 => 0.05,
            _ => 0.0
        };
    }

    private static double ComputeTimeOfDayLoad(DateTimeOffset now)
    {
        int hour = now.Hour;
        if (hour >= 23 || hour < 6)
        {
            return 0.18;
        }

        if (hour >= 20)
        {
            return 0.08;
        }

        return 0.0;
    }

    private static double ComputeEmotionalLoad(
        IReadOnlyList<CognitiveMetadata>? metadataList,
        IReadOnlyList<BehavioralEvent> events,
        DateTimeOffset now)
    {
        double load = 0.0;

        if (metadataList is { Count: > 0 })
        {
            int overwhelmCount = metadataList.Count(m => m.IsOverwhelmSignal);
            double avgValence = metadataList.Average(m => m.EmotionalValence);
            double maxArousal = metadataList.Max(m => m.Arousal);

            if (overwhelmCount > 0)
            {
                load += Math.Min(0.40, 0.25 + ((overwhelmCount - 1) * 0.08));
            }

            if (avgValence <= -0.3 && maxArousal >= 0.6)
            {
                load += 0.25;
            }
            else if (avgValence < -0.2)
            {
                load += 0.10;
            }
        }

        load += ComputeEventEmotionalLoad(events, now);
        return Math.Min(0.55, load);
    }

    private static double ComputeEventEmotionalLoad(IReadOnlyList<BehavioralEvent> events, DateTimeOffset now)
    {
        DateTimeOffset windowStart = now - TimeSpan.FromHours(3);
        int overwhelmSignals = 0;

        foreach (BehavioralEvent evt in events)
        {
            if (evt.EventType != BehavioralEventType.DumpCaptured || evt.OccurredAt < windowStart)
            {
                continue;
            }

            if (HasOverwhelmInPayload(evt.PayloadJson))
            {
                overwhelmSignals++;
            }
        }

        return overwhelmSignals switch
        {
            >= 2 => 0.30,
            1 => 0.15,
            _ => 0.0
        };
    }

    private static bool HasOverwhelmInPayload(string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson) || payloadJson == "{}")
        {
            return false;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(payloadJson);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (root.TryGetProperty("isOverwhelmSignal", out JsonElement flag)
                && flag.ValueKind == JsonValueKind.True)
            {
                return true;
            }

            if (root.TryGetProperty("emotionalValence", out JsonElement valEl)
                && root.TryGetProperty("arousal", out JsonElement arEl)
                && valEl.TryGetDouble(out double valence)
                && arEl.TryGetDouble(out double arousal))
            {
                return valence <= -0.5 && arousal >= 0.7;
            }
        }
        catch (JsonException)
        {
            return false;
        }

        return false;
    }

    private static EnergyLevel InferEnergyLevel(double overloadScore, DateTimeOffset now)
    {
        if (overloadScore >= 0.75)
        {
            return EnergyLevel.Overwhelmed;
        }

        if (overloadScore >= 0.55 || now.Hour >= 23 || now.Hour < 6)
        {
            return EnergyLevel.Low;
        }

        if (overloadScore <= 0.25 && now.Hour is >= 8 and <= 17)
        {
            return EnergyLevel.High;
        }

        return EnergyLevel.Medium;
    }

    private static FocusMode DeriveFocusMode(EnergyLevel energyLevel) => energyLevel switch
    {
        EnergyLevel.Overwhelmed => FocusMode.Recovery,
        EnergyLevel.Low => FocusMode.LightTasks,
        EnergyLevel.High => FocusMode.DeepWork,
        _ => FocusMode.Capture
    };
}
