using System.Globalization;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Adaptation;

internal sealed record InferredTraitCandidate(
    string Key,
    string Value,
    double Confidence,
    string EvidenceSummary);

internal static class BehavioralEventAnalyzer
{
    private const int MinCompletionsForPeakWindow = 3;
    private const int MinEveningEventsForPattern = 2;

    public static IReadOnlyList<InferredTraitCandidate> Analyze(
        IReadOnlyList<BehavioralEvent> events,
        IReadOnlyList<ThoughtAtom> atoms,
        int avoidanceDeferThreshold)
    {
        List<InferredTraitCandidate> candidates = [];

        InferredTraitCandidate? peakFocus = AnalyzePeakFocusHours(events);
        if (peakFocus is not null)
        {
            candidates.Add(peakFocus);
        }

        InferredTraitCandidate? eveningPattern = AnalyzeEveningEnergyPattern(events);
        if (eveningPattern is not null)
        {
            candidates.Add(eveningPattern);
        }

        InferredTraitCandidate? avoidedTopics = AvoidedTopicsAnalyzer.Analyze(atoms, events, avoidanceDeferThreshold);
        if (avoidedTopics is not null)
        {
            candidates.Add(avoidedTopics);
        }

        return candidates;
    }

    private static InferredTraitCandidate? AnalyzePeakFocusHours(IReadOnlyList<BehavioralEvent> events)
    {
        int[] completionsByHour = new int[24];
        int totalCompletions = 0;

        foreach (BehavioralEvent evt in events)
        {
            if (evt.EventType is BehavioralEventType.AtomCompleted or BehavioralEventType.AtomReviewed)
            {
                completionsByHour[evt.OccurredAt.Hour]++;
                totalCompletions++;
            }
        }

        if (totalCompletions < MinCompletionsForPeakWindow)
        {
            return null;
        }

        (int bestStartHour, int bestWindowCount) = FindPeakThreeHourWindow(completionsByHour);
        int endHour = (bestStartHour + 3) % 24;
        string windowLabel = string.Create(CultureInfo.InvariantCulture, $"{bestStartHour:D2}:00-{endHour:D2}:00");
        double confidence = Math.Clamp(0.45 + (totalCompletions * 0.04), 0.45, 0.95);
        string evidence = string.Create(
            CultureInfo.InvariantCulture,
            $"Inferred from {totalCompletions} completed/reviewed atoms ({bestWindowCount} within {windowLabel}).");

        return new InferredTraitCandidate(
            ProfileSynthesisService.PeakFocusHoursKey,
            windowLabel,
            Math.Round(confidence, 2),
            evidence);
    }

    private static (int BestStartHour, int BestCount) FindPeakThreeHourWindow(int[] completionsByHour)
    {
        int bestStartHour = 0;
        int bestWindowCount = -1;

        for (int hour = 0; hour < 24; hour++)
        {
            int windowCount = completionsByHour[hour]
                + completionsByHour[(hour + 1) % 24]
                + completionsByHour[(hour + 2) % 24];
            if (windowCount > bestWindowCount)
            {
                bestWindowCount = windowCount;
                bestStartHour = hour;
            }
        }

        return (bestStartHour, bestWindowCount);
    }

    private static InferredTraitCandidate? AnalyzeEveningEnergyPattern(IReadOnlyList<BehavioralEvent> events)
    {
        int completions = 0;
        int deferrals = 0;
        int lowReports = 0;
        int highReports = 0;
        int total = 0;

        foreach (BehavioralEvent evt in events)
        {
            if (evt.OccurredAt.Hour is < 18 or > 23)
            {
                continue;
            }

            total++;
            if (evt.EventType is BehavioralEventType.AtomCompleted or BehavioralEventType.AtomReviewed)
            {
                completions++;
            }
            else if (evt.EventType == BehavioralEventType.AtomDeferred)
            {
                deferrals++;
            }
            else if (evt.EventType == BehavioralEventType.StateReported)
            {
                ClassifyStateReport(evt.PayloadJson, ref lowReports, ref highReports);
            }
        }

        if (total < MinEveningEventsForPattern)
        {
            return null;
        }

        string pattern = ClassifyEveningPattern(completions, deferrals, lowReports, highReports);
        double confidence = Math.Clamp(0.45 + (total * 0.05), 0.45, 0.90);
        string evidence = string.Create(
            CultureInfo.InvariantCulture,
            $"Observed {total} evening events (18:00-23:59): {completions} completions, {deferrals} deferrals.");

        return new InferredTraitCandidate(
            ProfileSynthesisService.EveningEnergyPatternKey,
            pattern,
            Math.Round(confidence, 2),
            evidence);
    }

    private static void ClassifyStateReport(string payloadJson, ref int lowReports, ref int highReports)
    {
        EnergyLevel? reported = BehavioralEventPayloadParser.TryExtractReportedEnergy(payloadJson);
        if (reported is EnergyLevel.Low or EnergyLevel.Overwhelmed)
        {
            lowReports++;
        }
        else if (reported is EnergyLevel.Medium or EnergyLevel.High)
        {
            highReports++;
        }
    }

    private static string ClassifyEveningPattern(int completions, int deferrals, int lowReports, int highReports)
    {
        int lowScore = deferrals + (lowReports * 2);
        int highScore = completions + (highReports * 2);

        if (lowScore > highScore)
        {
            return "Low evening energy — prefer micro-steps or recovery after 18:00";
        }

        if (highScore > lowScore)
        {
            return "Sustained evening energy — productive after 18:00";
        }

        return "Balanced evening energy — suitable for light tasks and reflection";
    }
}
