using System.Globalization;
using System.Text;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Pipeline;

public static class VaultAtomFormatter
{
    public static string BuildAnchorId(Guid atomId) => $"atom:{atomId:D}";

    public static string BuildAnchorComment(Guid atomId) => $"<!-- {BuildAnchorId(atomId)} -->";

    public static string ResolveRelativePath(ThoughtAtom atom)
    {
        ArgumentNullException.ThrowIfNull(atom);

        if (atom.Kind == AtomKind.Reflection)
        {
            string dateSegment = atom.CreatedAt.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return $"dziennik/{dateSegment}.md";
        }

        string folder = atom.Kind switch
        {
            AtomKind.Task => "zadania",
            AtomKind.Knowledge => "wiedza",
            AtomKind.Idea => "pomysly",
            AtomKind.Problem => "problemy",
            AtomKind.Event => "wydarzenia",
            AtomKind.MetaRule => "reguly",
            _ => "notatki"
        };

        string slug = Slugify(atom.Title);
        string shortId = atom.Id.ToString("N", CultureInfo.InvariantCulture)[..8];
        return $"{folder}/{slug}-{shortId}.md";
    }

    public static string FormatStandaloneNote(ThoughtAtom atom, IReadOnlyList<string>? linkedTitles = null)
    {
        ArgumentNullException.ThrowIfNull(atom);

        StringBuilder builder = new();
        AppendFrontmatter(builder, atom);
        builder.AppendLine();
        builder.AppendLine(BuildAnchorComment(atom.Id));
        builder.Append("# ").AppendLine(atom.Title);
        builder.AppendLine();
        builder.AppendLine(atom.NormalizedContent);

        AppendCognitiveCallouts(builder, atom.Metadata);
        AppendRelatedWikilinks(builder, linkedTitles);

        return builder.ToString().TrimEnd() + "\n";
    }

    public static string FormatJournalSection(ThoughtAtom atom, IReadOnlyList<string>? linkedTitles = null)
    {
        ArgumentNullException.ThrowIfNull(atom);

        string timeStamp = atom.CreatedAt.ToUniversalTime().ToString("HH:mm 'UTC'", CultureInfo.InvariantCulture);
        StringBuilder builder = new();
        builder.AppendLine(BuildAnchorComment(atom.Id));
        builder.Append("## ").Append(timeStamp).Append(" - ").AppendLine(atom.Title);
        builder.AppendLine();
        builder.AppendLine(atom.NormalizedContent);

        if (atom.Tags.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine(string.Join(' ', atom.Tags.Select(t => $"#{t}")));
        }

        AppendRelatedWikilinks(builder, linkedTitles);
        return builder.ToString().TrimEnd() + "\n";
    }

    public static string FormatWikilink(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        string cleaned = title
            .Replace("[[", string.Empty, StringComparison.Ordinal)
            .Replace("]]", string.Empty, StringComparison.Ordinal)
            .Replace('|', '-')
            .Replace('#', '-')
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();

        return string.IsNullOrEmpty(cleaned) ? string.Empty : $"[[{cleaned}]]";
    }

    private static void AppendFrontmatter(StringBuilder builder, ThoughtAtom atom)
    {
        builder.AppendLine("---");
        builder.Append("id: ").AppendLine(QuoteYaml(atom.Id.ToString("D")));
        builder.Append("source_dump_id: ").AppendLine(QuoteYaml(atom.SourceDumpId.ToString("D")));
        builder.Append("kind: ").AppendLine(atom.Kind.ToString().ToLowerInvariant());
        builder.Append("lifecycle_state: ").AppendLine(atom.LifecycleState.ToString().ToLowerInvariant());
        builder.Append("created_at: ").AppendLine(QuoteYaml(FormatTimestamp(atom.CreatedAt)));
        builder.Append("updated_at: ").AppendLine(QuoteYaml(FormatTimestamp(atom.UpdatedAt)));
        builder.Append("emotional_valence: ").AppendLine(atom.Metadata.EmotionalValence.ToString("0.###", CultureInfo.InvariantCulture));
        builder.Append("arousal: ").AppendLine(atom.Metadata.Arousal.ToString("0.###", CultureInfo.InvariantCulture));
        builder.Append("activation_friction: ").AppendLine(atom.Metadata.ActivationFriction.ToString().ToLowerInvariant());
        builder.Append("required_energy: ").AppendLine(atom.Metadata.RequiredEnergy.ToString().ToLowerInvariant());
        builder.Append("urgency: ").AppendLine(atom.Metadata.Urgency.ToString().ToLowerInvariant());

        if (atom.Metadata.DueAt.HasValue)
        {
            builder.Append("due_at: ").AppendLine(QuoteYaml(FormatTimestamp(atom.Metadata.DueAt.Value)));
        }

        if (atom.Tags.Count > 0)
        {
            builder.AppendLine("tags:");
            foreach (string tag in atom.Tags)
            {
                builder.Append("  - ").AppendLine(QuoteYaml(tag));
            }
        }

        builder.AppendLine("---");
    }

    private static void AppendCognitiveCallouts(StringBuilder builder, CognitiveMetadata metadata)
    {
        if (!string.IsNullOrWhiteSpace(metadata.MicroStep))
        {
            builder.AppendLine();
            builder.Append("> **Mikrokrok:** ").AppendLine(metadata.MicroStep);
        }

        if (!string.IsNullOrWhiteSpace(metadata.MnemonicCue))
        {
            builder.AppendLine();
            builder.Append("> **Skojarzenie:** ").AppendLine(metadata.MnemonicCue);
        }
    }

    private static void AppendRelatedWikilinks(StringBuilder builder, IReadOnlyList<string>? linkedTitles)
    {
        if (linkedTitles is null || linkedTitles.Count == 0)
        {
            return;
        }

        List<string> wikilinks = linkedTitles
            .Select(FormatWikilink)
            .Where(link => !string.IsNullOrEmpty(link))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (wikilinks.Count == 0)
        {
            return;
        }

        builder.AppendLine();
        builder.AppendLine("## Powiązania");
        foreach (string link in wikilinks)
        {
            builder.Append("- ").AppendLine(link);
        }
    }

    private static string Slugify(string title)
    {
        StringBuilder slug = new();
        bool previousHyphen = false;

        foreach (char rawChar in title.Trim().ToLowerInvariant())
        {
            char ch = TransliteratePolish(rawChar);
            if (char.IsAsciiLetterOrDigit(ch))
            {
                slug.Append(ch);
                previousHyphen = false;
            }
            else if (!previousHyphen && slug.Length > 0)
            {
                slug.Append('-');
                previousHyphen = true;
            }

            if (slug.Length >= 40)
            {
                break;
            }
        }

        string cleaned = slug.ToString().Trim('-');
        return string.IsNullOrEmpty(cleaned) ? "notatka" : cleaned;
    }

    private static char TransliteratePolish(char ch) =>
        ch switch
        {
            'ą' => 'a',
            'ć' => 'c',
            'ę' => 'e',
            'ł' => 'l',
            'ń' => 'n',
            'ó' => 'o',
            'ś' => 's',
            'ź' or 'ż' => 'z',
            _ => ch
        };

    private static string QuoteYaml(string value)
    {
        string escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ');
        return $"\"{escaped}\"";
    }

    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
}
