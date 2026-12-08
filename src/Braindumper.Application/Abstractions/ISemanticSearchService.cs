namespace Braindumper.Application.Abstractions;

public sealed record SemanticSearchMatch(
    Guid AtomId,
    string Title,
    string Snippet,
    string? VaultRelativePath,
    double CombinedScore,
    double? LexicalScore,
    double? VectorScore);

public interface ISemanticSearchService
{
    Task<IReadOnlyList<SemanticSearchMatch>> SearchHybridAsync(
        string query,
        float[]? queryEmbedding = null,
        int topK = 5,
        CancellationToken cancellationToken = default);
}
