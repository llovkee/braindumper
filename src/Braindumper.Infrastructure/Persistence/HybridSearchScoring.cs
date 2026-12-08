using System.Text;
using Braindumper.Application.Abstractions;

namespace Braindumper.Infrastructure.Persistence;

internal sealed record LexicalSearchCandidate(
    Guid AtomId,
    string Title,
    string NormalizedContent,
    string? VaultRelativePath,
    string Snippet,
    double PositiveBm25Score);

internal sealed record VectorSearchCandidate(
    Guid AtomId,
    string Title,
    string NormalizedContent,
    string? VaultRelativePath,
    double CosineSimilarity);

internal static class HybridSearchScoring
{
    public const double DefaultRrfK = 60.0;
    private const int MaxQueryTokens = 16;
    private const int MaxFallbackSnippetLength = 180;

    public static string? BuildSafeFts5MatchQuery(string? rawQuery)
    {
        if (string.IsNullOrWhiteSpace(rawQuery))
        {
            return null;
        }

        List<string> tokens = ExtractTokens(rawQuery);
        if (tokens.Count == 0)
        {
            return null;
        }

        return string.Join(" OR ", tokens.Select(token => $"\"{token}\"*"));
    }

    public static double ComputeCosineSimilarity(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        if (left.Length == 0 || left.Length != right.Length)
        {
            return 0.0;
        }

        double dot = 0.0;
        double normLeft = 0.0;
        double normRight = 0.0;

        for (int i = 0; i < left.Length; i++)
        {
            double l = left[i];
            double r = right[i];
            dot += l * r;
            normLeft += l * l;
            normRight += r * r;
        }

        if (normLeft <= 0.0 || normRight <= 0.0 || double.IsNaN(dot))
        {
            return 0.0;
        }

        double similarity = dot / (Math.Sqrt(normLeft) * Math.Sqrt(normRight));
        return double.IsFinite(similarity) ? similarity : 0.0;
    }

    public static IReadOnlyList<SemanticSearchMatch> FuseWithRrf(
        IReadOnlyList<LexicalSearchCandidate> lexicalCandidates,
        IReadOnlyList<VectorSearchCandidate> vectorCandidates,
        int topK,
        double rrfK = DefaultRrfK)
    {
        if (topK <= 0 || (lexicalCandidates.Count == 0 && vectorCandidates.Count == 0))
        {
            return [];
        }

        Dictionary<Guid, FusedEntry> entries = [];

        for (int i = 0; i < lexicalCandidates.Count; i++)
        {
            LexicalSearchCandidate item = lexicalCandidates[i];
            double contribution = 1.0 / (rrfK + i + 1);
            entries[item.AtomId] = new FusedEntry(
                item.AtomId,
                item.Title,
                item.Snippet,
                item.VaultRelativePath,
                contribution,
                item.PositiveBm25Score,
                VectorScore: null);
        }

        for (int i = 0; i < vectorCandidates.Count; i++)
        {
            VectorSearchCandidate item = vectorCandidates[i];
            double contribution = 1.0 / (rrfK + i + 1);

            if (entries.TryGetValue(item.AtomId, out FusedEntry? existing))
            {
                entries[item.AtomId] = existing with
                {
                    CombinedScore = existing.CombinedScore + contribution,
                    VectorScore = item.CosineSimilarity
                };
            }
            else
            {
                entries[item.AtomId] = new FusedEntry(
                    item.AtomId,
                    item.Title,
                    BuildFallbackSnippet(item.NormalizedContent),
                    item.VaultRelativePath,
                    contribution,
                    LexicalScore: null,
                    item.CosineSimilarity);
            }
        }

        return entries.Values
            .OrderByDescending(entry => entry.CombinedScore)
            .ThenByDescending(entry => entry.VectorScore ?? double.MinValue)
            .ThenByDescending(entry => entry.LexicalScore ?? double.MinValue)
            .Take(topK)
            .Select(entry => new SemanticSearchMatch(
                entry.AtomId,
                entry.Title,
                entry.Snippet,
                entry.VaultRelativePath,
                entry.CombinedScore,
                entry.LexicalScore,
                entry.VectorScore))
            .ToList();
    }

    public static string BuildFallbackSnippet(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return string.Empty;
        }

        string trimmed = content.Trim();
        return trimmed.Length <= MaxFallbackSnippetLength
            ? trimmed
            : $"{trimmed[..MaxFallbackSnippetLength].TrimEnd()}...";
    }

    private static List<string> ExtractTokens(string rawQuery)
    {
        List<string> tokens = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        StringBuilder current = new();

        foreach (char c in rawQuery)
        {
            if (char.IsLetterOrDigit(c))
            {
                current.Append(c);
            }
            else if (current.Length > 0)
            {
                TryAddToken(current, seen, tokens);
            }
        }

        if (current.Length > 0)
        {
            TryAddToken(current, seen, tokens);
        }

        return tokens;
    }

    private static void TryAddToken(StringBuilder current, HashSet<string> seen, List<string> tokens)
    {
        string token = current.ToString();
        current.Clear();

        if (tokens.Count < MaxQueryTokens && seen.Add(token))
        {
            tokens.Add(token);
        }
    }

    private sealed record FusedEntry(
        Guid AtomId,
        string Title,
        string Snippet,
        string? VaultRelativePath,
        double CombinedScore,
        double? LexicalScore,
        double? VectorScore);
}
