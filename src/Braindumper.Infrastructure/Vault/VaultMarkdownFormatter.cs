using System.Globalization;
using System.Text;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;
using YamlDotNet.Serialization;

namespace Braindumper.Infrastructure.Vault;

public sealed class VaultMarkdownFormatter
{
    private readonly ISerializer _yamlSerializer;

    public VaultMarkdownFormatter()
    {
        _yamlSerializer = new SerializerBuilder()
            .DisableAliases()
            .Build();
    }

    public static string BuildAnchor(Guid atomId) => $"<!-- atom:{atomId:D} -->";

    public static string FormatWikilink(string target, string? alias = null)
    {
        string sanitizedTarget = SanitizeWikilinkSegment(target);
        if (string.IsNullOrEmpty(sanitizedTarget))
        {
            return string.Empty;
        }

        if (string.IsNullOrWhiteSpace(alias))
        {
            return $"[[{sanitizedTarget}]]";
        }

        string sanitizedAlias = SanitizeWikilinkSegment(alias);
        return string.IsNullOrEmpty(sanitizedAlias)
            ? $"[[{sanitizedTarget}]]"
            : $"[[{sanitizedTarget}|{sanitizedAlias}]]";
    }

    public string FormatAtomNote(ThoughtAtom atom, IReadOnlyList<string>? linkedTitles = null)
    {
        ArgumentNullException.ThrowIfNull(atom);

        Dictionary<string, object> frontmatter = BuildAtomFrontmatter(atom);
        string yaml = _yamlSerializer.Serialize(frontmatter).TrimEnd();

        StringBuilder builder = new();
        builder.AppendLine("---");
        builder.AppendLine(yaml);
        builder.AppendLine("---");
        builder.AppendLine();
        builder.AppendLine(BuildAnchor(atom.Id));
        builder.Append("# ").AppendLine(atom.Title);
        builder.AppendLine();
        builder.AppendLine(atom.NormalizedContent);

        AppendCognitiveCallouts(builder, atom.Metadata);
        AppendRelatedLinks(builder, linkedTitles);

        return builder.ToString().TrimEnd() + "\n";
    }

    public static string FormatAtomSection(ThoughtAtom atom, IReadOnlyList<string>? linkedTitles = null)
    {
        ArgumentNullException.ThrowIfNull(atom);

        StringBuilder builder = new();
        builder.AppendLine(BuildAnchor(atom.Id));
        builder.Append("## ").AppendLine(atom.Title);
        builder.AppendLine();
        builder.AppendLine(atom.NormalizedContent);

        if (atom.Tags.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine(string.Join(' ', atom.Tags.Select(tag => $"#{tag}")));
        }

        AppendCognitiveCallouts(builder, atom.Metadata);
        AppendRelatedLinks(builder, linkedTitles);

        return builder.ToString().TrimEnd() + "\n";
    }

    public string FormatAdaptationRule(AdaptationRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        Dictionary<string, object> frontmatter = new()
        {
            ["id"] = rule.Id.ToString("D"),
            ["name"] = rule.Name,
            ["version"] = rule.Version,
            ["is_enabled"] = rule.IsEnabled,
            ["created_at"] = FormatTimestamp(rule.CreatedAt),
            ["updated_at"] = FormatTimestamp(rule.UpdatedAt)
        };

        if (rule.ApprovedAt.HasValue)
        {
            frontmatter["approved_at"] = FormatTimestamp(rule.ApprovedAt.Value);
        }

        string yaml = _yamlSerializer.Serialize(frontmatter).TrimEnd();

        StringBuilder builder = new();
        builder.AppendLine("---");
        builder.AppendLine(yaml);
        builder.AppendLine("---");
        builder.AppendLine();
        builder.Append("# ").AppendLine(rule.Name);
        builder.AppendLine();
        builder.AppendLine("## Trigger");
        builder.AppendLine(rule.TriggerDescription);
        builder.AppendLine();
        builder.AppendLine("## Instructions");
        builder.AppendLine(rule.Instructions);

        return builder.ToString().TrimEnd() + "\n";
    }

    private static Dictionary<string, object> BuildAtomFrontmatter(ThoughtAtom atom)
    {
        Dictionary<string, object> data = new()
        {
            ["id"] = atom.Id.ToString("D"),
            ["source_dump_id"] = atom.SourceDumpId.ToString("D"),
            ["kind"] = atom.Kind.ToString().ToLowerInvariant(),
            ["lifecycle_state"] = atom.LifecycleState.ToString().ToLowerInvariant(),
            ["created_at"] = FormatTimestamp(atom.CreatedAt),
            ["updated_at"] = FormatTimestamp(atom.UpdatedAt),
            ["emotional_valence"] = atom.Metadata.EmotionalValence,
            ["arousal"] = atom.Metadata.Arousal,
            ["activation_friction"] = atom.Metadata.ActivationFriction.ToString().ToLowerInvariant(),
            ["required_energy"] = atom.Metadata.RequiredEnergy.ToString().ToLowerInvariant(),
            ["urgency"] = atom.Metadata.Urgency.ToString().ToLowerInvariant(),
            ["defer_count"] = atom.DeferCount
        };

        if (atom.Tags.Count > 0)
        {
            data["tags"] = atom.Tags.ToArray();
        }

        if (atom.Metadata.DueAt.HasValue)
        {
            data["due_at"] = FormatTimestamp(atom.Metadata.DueAt.Value);
        }

        return data;
    }

    private static void AppendCognitiveCallouts(StringBuilder builder, CognitiveMetadata metadata)
    {
        if (!string.IsNullOrWhiteSpace(metadata.MicroStep))
        {
            builder.AppendLine();
            builder.Append("> **Micro-step:** ").AppendLine(metadata.MicroStep);
        }

        if (!string.IsNullOrWhiteSpace(metadata.MnemonicCue))
        {
            builder.AppendLine();
            builder.Append("> **Mnemonic cue:** ").AppendLine(metadata.MnemonicCue);
        }
    }

    private static void AppendRelatedLinks(StringBuilder builder, IReadOnlyList<string>? linkedTitles)
    {
        if (linkedTitles is null || linkedTitles.Count == 0)
        {
            return;
        }

        List<string> wikilinks = linkedTitles
            .Select(title => FormatWikilink(title))
            .Where(link => !string.IsNullOrEmpty(link))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (wikilinks.Count == 0)
        {
            return;
        }

        builder.AppendLine();
        builder.AppendLine("## Related");
        foreach (string link in wikilinks)
        {
            builder.Append("- ").AppendLine(link);
        }
    }

    private static string SanitizeWikilinkSegment(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        string cleaned = raw
            .Replace("[[", string.Empty, StringComparison.Ordinal)
            .Replace("]]", string.Empty, StringComparison.Ordinal)
            .Replace('|', '-')
            .Replace('#', '-')
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();

        return cleaned;
    }

    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
}
