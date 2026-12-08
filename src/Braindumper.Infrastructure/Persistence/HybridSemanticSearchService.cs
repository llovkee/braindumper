using Braindumper.Application.Abstractions;
using Braindumper.Domain.Thoughts;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

public sealed class HybridSemanticSearchService : ISemanticSearchService
{
    private const int MinimumCandidatePool = 20;
    private const int CandidatePoolMultiplier = 4;

    private readonly SqliteConnectionFactory _connectionFactory;

    public HybridSemanticSearchService(SqliteConnectionFactory connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<SemanticSearchMatch>> SearchHybridAsync(
        string query,
        float[]? queryEmbedding = null,
        int topK = 5,
        CancellationToken cancellationToken = default)
    {
        if (topK <= 0)
        {
            return [];
        }

        string? ftsQuery = HybridSearchScoring.BuildSafeFts5MatchQuery(query);
        bool hasEmbedding = queryEmbedding is { Length: > 0 };

        if (ftsQuery is null && !hasEmbedding)
        {
            return [];
        }

        int candidateLimit = Math.Max(topK * CandidatePoolMultiplier, MinimumCandidatePool);
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);

        IReadOnlyList<LexicalSearchCandidate> lexicalCandidates = ftsQuery is null
            ? []
            : await SearchLexicalAsync(connection, ftsQuery, candidateLimit, cancellationToken);

        IReadOnlyList<VectorSearchCandidate> vectorCandidates = hasEmbedding
            ? await SearchVectorAsync(connection, queryEmbedding!, candidateLimit, cancellationToken)
            : [];

        return HybridSearchScoring.FuseWithRrf(lexicalCandidates, vectorCandidates, topK);
    }

    private static async Task<IReadOnlyList<LexicalSearchCandidate>> SearchLexicalAsync(
        SqliteConnection connection,
        string ftsQuery,
        int limit,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT a.id,
                   a.title,
                   a.normalized_content,
                   a.vault_relative_path,
                   bm25(atoms_fts, 0.0, 3.0, 1.5, 2.0, 1.0, 1.0) AS bm25_rank,
                   snippet(atoms_fts, 2, '[', ']', '...', 18) AS snippet_text
            FROM atoms_fts
            INNER JOIN thought_atoms a ON a.id = atoms_fts.atom_id
            WHERE atoms_fts MATCH @matchQuery
              AND a.lifecycle_state != @archived
            ORDER BY bm25_rank ASC
            LIMIT @limit;
            """;

        command.Parameters.AddWithValue("@matchQuery", ftsQuery);
        command.Parameters.AddWithValue("@archived", (int)AtomLifecycleState.Archived);
        command.Parameters.AddWithValue("@limit", limit);

        List<LexicalSearchCandidate> results = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            string normalizedContent = reader.GetString(2);
            double bm25Rank = reader.GetDouble(4);
            string rawSnippet = SqliteValueConverter.GetNullableString(reader, 5) ?? string.Empty;
            string snippet = string.IsNullOrWhiteSpace(rawSnippet)
                ? HybridSearchScoring.BuildFallbackSnippet(normalizedContent)
                : rawSnippet;

            results.Add(new LexicalSearchCandidate(
                AtomId: SqliteValueConverter.ParseGuid(reader.GetString(0)),
                Title: reader.GetString(1),
                NormalizedContent: normalizedContent,
                VaultRelativePath: SqliteValueConverter.GetNullableString(reader, 3),
                Snippet: snippet,
                PositiveBm25Score: Math.Max(0.0, -bm25Rank)));
        }

        return results;
    }

    private static async Task<IReadOnlyList<VectorSearchCandidate>> SearchVectorAsync(
        SqliteConnection connection,
        float[] queryEmbedding,
        int limit,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT a.id,
                   a.title,
                   a.normalized_content,
                   a.vault_relative_path,
                   e.vector_blob
            FROM atom_embeddings e
            INNER JOIN thought_atoms a ON a.id = e.atom_id
            WHERE e.dimensions = @dimensions
              AND a.lifecycle_state != @archived;
            """;

        command.Parameters.AddWithValue("@dimensions", queryEmbedding.Length);
        command.Parameters.AddWithValue("@archived", (int)AtomLifecycleState.Archived);

        List<VectorSearchCandidate> scored = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            byte[] blob = (byte[])reader.GetValue(4);
            float[] vector = SqliteValueConverter.DecodeEmbedding(blob);
            double cosine = HybridSearchScoring.ComputeCosineSimilarity(queryEmbedding, vector);
            if (cosine <= 0.0)
            {
                continue;
            }

            scored.Add(new VectorSearchCandidate(
                AtomId: SqliteValueConverter.ParseGuid(reader.GetString(0)),
                Title: reader.GetString(1),
                NormalizedContent: reader.GetString(2),
                VaultRelativePath: SqliteValueConverter.GetNullableString(reader, 3),
                CosineSimilarity: cosine));
        }

        return scored
            .OrderByDescending(candidate => candidate.CosineSimilarity)
            .Take(limit)
            .ToList();
    }
}
