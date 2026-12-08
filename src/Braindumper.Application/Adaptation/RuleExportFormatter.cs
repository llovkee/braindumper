using System.Globalization;
using System.Text;
using Braindumper.Application.Abstractions;
using Braindumper.Domain.Adaptation;

namespace Braindumper.Application.Adaptation;

internal static class RuleExportFormatter
{
    public static string BuildUnifiedDiffPreview(AdaptationRule? existingRule, RuleUpsertRequest proposed)
    {
        ArgumentNullException.ThrowIfNull(proposed);

        StringBuilder builder = new();
        string oldHeader = existingRule is null
            ? "--- /dev/null"
            : string.Create(CultureInfo.InvariantCulture, $"--- a/{existingRule.Name} (v{existingRule.Version})");

        builder.AppendLine(oldHeader);
        builder.Append("+++ b/").Append(proposed.Name.Trim()).AppendLine(" (proposed)");

        AppendFieldDiff(builder, "Name", existingRule?.Name, proposed.Name.Trim());
        AppendFieldDiff(builder, "Trigger", existingRule?.TriggerDescription, proposed.TriggerDescription.Trim());
        AppendFieldDiff(builder, "Instructions", existingRule?.Instructions, proposed.Instructions.Trim());

        if (!string.IsNullOrWhiteSpace(proposed.ChangeSummary))
        {
            builder.AppendLine("@@ ChangeSummary @@");
            builder.Append("+ ").AppendLine(proposed.ChangeSummary.Trim());
        }

        return builder.ToString().TrimEnd();
    }

    public static string BuildRuleFileName(AdaptationRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        StringBuilder slug = new();
        bool previousHyphen = false;

        foreach (char ch in rule.Name.Trim().ToLowerInvariant())
        {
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

        string cleanSlug = slug.ToString().Trim('-');
        if (string.IsNullOrEmpty(cleanSlug))
        {
            cleanSlug = "rule";
        }

        string shortId = rule.Id.ToString("N", CultureInfo.InvariantCulture)[..8];
        return $"{cleanSlug}-{shortId}.md";
    }

    public static string FormatRuleMarkdown(AdaptationRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        StringBuilder builder = new();
        builder.AppendLine("---");
        builder.Append("id: ").AppendLine(QuoteYaml(rule.Id.ToString("D")));
        builder.Append("name: ").AppendLine(QuoteYaml(rule.Name));
        builder.Append("version: ").AppendLine(rule.Version.ToString(CultureInfo.InvariantCulture));
        builder.Append("is_enabled: ").AppendLine(rule.IsEnabled ? "true" : "false");
        builder.Append("created_at: ").AppendLine(QuoteYaml(FormatTimestamp(rule.CreatedAt)));
        builder.Append("updated_at: ").AppendLine(QuoteYaml(FormatTimestamp(rule.UpdatedAt)));

        if (rule.ApprovedAt.HasValue)
        {
            builder.Append("approved_at: ").AppendLine(QuoteYaml(FormatTimestamp(rule.ApprovedAt.Value)));
        }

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

    private static void AppendFieldDiff(StringBuilder builder, string fieldName, string? previous, string next)
    {
        if (string.Equals(previous, next, StringComparison.Ordinal))
        {
            return;
        }

        builder.Append("@@ ").Append(fieldName).AppendLine(" @@");

        if (!string.IsNullOrEmpty(previous))
        {
            foreach (string line in SplitLines(previous))
            {
                builder.Append("- ").AppendLine(line);
            }
        }

        foreach (string line in SplitLines(next))
        {
            builder.Append("+ ").AppendLine(line);
        }
    }

    private static string[] SplitLines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');

    private static string QuoteYaml(string value)
    {
        string escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }

    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
}
