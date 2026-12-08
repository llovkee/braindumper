using System.Text.Json;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Adaptation;

internal static class BehavioralEventPayloadParser
{
    public static EnergyLevel? TryExtractReportedEnergy(string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson) || payloadJson == "{}")
        {
            return null;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(payloadJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("energyLevel", out JsonElement el))
            {
                return null;
            }

            if (el.ValueKind == JsonValueKind.String
                && Enum.TryParse(el.GetString(), ignoreCase: true, out EnergyLevel parsed))
            {
                return parsed;
            }

            if (el.ValueKind == JsonValueKind.Number
                && el.TryGetInt32(out int num)
                && Enum.IsDefined((EnergyLevel)num))
            {
                return (EnergyLevel)num;
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }

    public static IReadOnlyList<string> ExtractTopics(string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson) || payloadJson == "{}")
        {
            return [];
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(payloadJson);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            List<string> topics = [];
            if (root.TryGetProperty("tags", out JsonElement tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in tagsEl.EnumerateArray())
                {
                    string? tag = item.GetString();
                    if (!string.IsNullOrWhiteSpace(tag))
                    {
                        topics.Add(tag.Trim().ToLowerInvariant());
                    }
                }
            }

            if (topics.Count == 0 && root.TryGetProperty("topic", out JsonElement topicEl))
            {
                string? topic = topicEl.GetString();
                if (!string.IsNullOrWhiteSpace(topic))
                {
                    topics.Add(topic.Trim().ToLowerInvariant());
                }
            }

            return topics;
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
