using System.Globalization;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Adaptation;

internal static class AvoidedTopicsAnalyzer
{
    public static InferredTraitCandidate? Analyze(
        IReadOnlyList<ThoughtAtom> atoms,
        IReadOnlyList<BehavioralEvent> events,
        int avoidanceDeferThreshold)
    {
        int threshold = Math.Max(1, avoidanceDeferThreshold);
        Dictionary<string, int> topicWeights = new(StringComparer.OrdinalIgnoreCase);
        int avoidedAtomCount = CollectAvoidedAtomTopics(atoms, threshold, topicWeights);
        AccumulateAvoidedTopicsFromEvents(events, threshold, topicWeights);

        if (topicWeights.Count == 0)
        {
            return null;
        }

        List<string> topTopics = topicWeights
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .Select(kv => kv.Key)
            .ToList();

        double confidence = Math.Clamp(0.50 + (Math.Max(avoidedAtomCount, topTopics.Count) * 0.10), 0.50, 0.95);
        string evidence = string.Create(
            CultureInfo.InvariantCulture,
            $"Detected repeated deferrals (>= {threshold}x) across {topTopics.Count} topic(s).");

        return new InferredTraitCandidate(
            ProfileSynthesisService.AvoidedTopicsKey,
            string.Join(", ", topTopics),
            Math.Round(confidence, 2),
            evidence);
    }

    private static int CollectAvoidedAtomTopics(
        IReadOnlyList<ThoughtAtom> atoms,
        int threshold,
        Dictionary<string, int> topicWeights)
    {
        int avoidedAtomCount = 0;

        foreach (ThoughtAtom atom in atoms)
        {
            if (atom.DeferCount < threshold)
            {
                continue;
            }

            avoidedAtomCount++;
            if (atom.Tags.Count > 0)
            {
                foreach (string tag in atom.Tags)
                {
                    topicWeights[tag] = topicWeights.GetValueOrDefault(tag) + atom.DeferCount;
                }
            }
            else
            {
                topicWeights[atom.Title] = topicWeights.GetValueOrDefault(atom.Title) + atom.DeferCount;
            }
        }

        return avoidedAtomCount;
    }

    private static void AccumulateAvoidedTopicsFromEvents(
        IReadOnlyList<BehavioralEvent> events,
        int threshold,
        Dictionary<string, int> topicWeights)
    {
        Dictionary<string, int> deferCountsByTopic = new(StringComparer.OrdinalIgnoreCase);

        foreach (BehavioralEvent evt in events)
        {
            if (evt.EventType != BehavioralEventType.AtomDeferred)
            {
                continue;
            }

            foreach (string topic in BehavioralEventPayloadParser.ExtractTopics(evt.PayloadJson))
            {
                deferCountsByTopic[topic] = deferCountsByTopic.GetValueOrDefault(topic) + 1;
            }
        }

        foreach ((string topic, int count) in deferCountsByTopic)
        {
            if (count >= threshold)
            {
                topicWeights[topic] = Math.Max(topicWeights.GetValueOrDefault(topic), count);
            }
        }
    }
}
