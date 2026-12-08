using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Braindumper.Infrastructure.Actions;

public sealed record CalendarEventSpec(
    string Uid,
    string Summary,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    DateTimeOffset StampUtc,
    string? Description = null,
    string? Location = null);

public static partial class IcsEventBuilder
{
    private const int MaxOctetsPerLine = 75;
    private const string CrLf = "\r\n";

    public static async Task<string> WriteAtomicallyAsync(
        string exportDirectory,
        CalendarEventSpec spec,
        string icsContent,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(exportDirectory);

        string slug = BuildSlug(spec.Summary);
        string timestampPart = spec.StartUtc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        string uniqueSuffix = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..8];
        string fileName = $"{timestampPart}-{slug}-{uniqueSuffix}.ics";
        string finalPath = Path.Combine(exportDirectory, fileName);
        string tempPath = Path.Combine(exportDirectory, $".{fileName}.{Guid.NewGuid():N}.tmp");

        await File.WriteAllTextAsync(tempPath, icsContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);
        File.Move(tempPath, finalPath, overwrite: true);
        return finalPath;
    }

    private static string BuildSlug(string title)
    {
        string cleaned = NonSlugCharsRegex().Replace(title.Trim().ToLowerInvariant(), "-").Trim('-');
        if (string.IsNullOrEmpty(cleaned))
        {
            return "event";
        }

        return cleaned.Length > 40 ? cleaned[..40].TrimEnd('-') : cleaned;
    }

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonSlugCharsRegex();

    public static string Build(CalendarEventSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Uid);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Summary);

        StringBuilder builder = new();
        AppendFoldedLine(builder, "BEGIN:VCALENDAR");
        AppendFoldedLine(builder, "VERSION:2.0");
        AppendFoldedLine(builder, "PRODID:-//Braindumper//CalendarPlugin//EN");
        AppendFoldedLine(builder, "CALSCALE:GREGORIAN");
        AppendFoldedLine(builder, "METHOD:PUBLISH");
        AppendFoldedLine(builder, "BEGIN:VEVENT");
        AppendFoldedLine(builder, $"UID:{SanitizeSingleLine(spec.Uid)}");
        AppendFoldedLine(builder, $"DTSTAMP:{FormatUtcTimestamp(spec.StampUtc)}");
        AppendFoldedLine(builder, $"DTSTART:{FormatUtcTimestamp(spec.StartUtc)}");
        AppendFoldedLine(builder, $"DTEND:{FormatUtcTimestamp(spec.EndUtc)}");
        AppendFoldedLine(builder, $"SUMMARY:{EscapeText(spec.Summary)}");

        if (!string.IsNullOrWhiteSpace(spec.Description))
        {
            AppendFoldedLine(builder, $"DESCRIPTION:{EscapeText(spec.Description)}");
        }

        if (!string.IsNullOrWhiteSpace(spec.Location))
        {
            AppendFoldedLine(builder, $"LOCATION:{EscapeText(spec.Location)}");
        }

        AppendFoldedLine(builder, "END:VEVENT");
        AppendFoldedLine(builder, "END:VCALENDAR");
        return builder.ToString();
    }

    public static string EscapeText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        StringBuilder escaped = new(value.Length + 8);
        for (int index = 0; index < value.Length; index++)
        {
            char ch = value[index];
            switch (ch)
            {
                case '\\':
                    escaped.Append("\\\\");
                    break;
                case ';':
                    escaped.Append("\\;");
                    break;
                case ',':
                    escaped.Append("\\,");
                    break;
                case '\r':
                    if (index + 1 < value.Length && value[index + 1] == '\n')
                    {
                        index++;
                    }

                    escaped.Append("\\n");
                    break;
                case '\n':
                    escaped.Append("\\n");
                    break;
                default:
                    escaped.Append(ch);
                    break;
            }
        }

        return escaped.ToString();
    }

    private static string FormatUtcTimestamp(DateTimeOffset timestamp) =>
        timestamp.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static string SanitizeSingleLine(string value) =>
        value.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal)
            .Trim();

    private static void AppendFoldedLine(StringBuilder builder, string line)
    {
        int currentOctets = 0;
        int lineLimit = MaxOctetsPerLine;

        foreach (Rune rune in line.EnumerateRunes())
        {
            int runeOctets = rune.Utf8SequenceLength;
            if (currentOctets + runeOctets > lineLimit)
            {
                builder.Append(CrLf);
                builder.Append(' ');
                currentOctets = 1;
            }

            builder.Append(rune);
            currentOctets += runeOctets;
        }

        builder.Append(CrLf);
    }
}
