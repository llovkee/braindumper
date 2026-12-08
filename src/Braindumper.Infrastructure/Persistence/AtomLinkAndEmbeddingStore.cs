using Braindumper.Application.Abstractions;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

internal sealed class AtomLinkAndEmbeddingStore
{
    private const int SqliteConstraintErrorCode = 19;

    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly IClock? _clock;

    public AtomLinkAndEmbeddingStore(SqliteConnectionFactory connectionFactory, IClock? clock)
    {
        _connectionFactory = connectionFactory;
        _clock = clock;
    }

    public async Task<Result> AddLinksAsync(IReadOnlyList<AtomLink> links, CancellationToken cancellationToken)
    {
        if (links.Count == 0)
        {
            return Result.Success();
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteTransaction transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            foreach (AtomLink link in links)
            {
                await UpsertLinkAsync(connection, transaction, link, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure(Error.Conflict("atom_link.constraint_violation", ex.Message));
        }
    }

    public async Task<IReadOnlyList<AtomLink>> GetLinksForAtomAsync(Guid atomId, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, source_atom_id, target_atom_id, link_type, confidence, created_at
            FROM atom_links
            WHERE source_atom_id = @atomId OR target_atom_id = @atomId
            ORDER BY confidence DESC, created_at DESC;
            """;
        command.Parameters.AddWithValue("@atomId", SqliteValueConverter.FormatGuid(atomId));

        return await ReadLinkListAsync(command, cancellationToken);
    }

    public async Task<IReadOnlyList<AtomLink>> GetAllLinksAsync(int limit, CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            return [];
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, source_atom_id, target_atom_id, link_type, confidence, created_at
            FROM atom_links
            ORDER BY created_at DESC
            LIMIT @limit;
            """;
        command.Parameters.AddWithValue("@limit", limit);

        return await ReadLinkListAsync(command, cancellationToken);
    }

    public async Task<Result> UpsertEmbeddingAsync(
        Guid atomId,
        float[] embedding,
        string modelName,
        CancellationToken cancellationToken)
    {
        if (atomId == Guid.Empty || embedding is null || embedding.Length == 0 || string.IsNullOrWhiteSpace(modelName))
        {
            return Result.Failure(
                Error.Validation("atom_embedding.invalid", "Embedding requires a valid atomId, non-empty vector, and modelName."));
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO atom_embeddings (atom_id, model_name, dimensions, vector_blob, updated_at)
            VALUES (@atomId, @modelName, @dimensions, @vectorBlob, @updatedAt)
            ON CONFLICT(atom_id) DO UPDATE SET
                model_name = excluded.model_name,
                dimensions = excluded.dimensions,
                vector_blob = excluded.vector_blob,
                updated_at = excluded.updated_at;
            """;

        DateTimeOffset now = _clock?.UtcNow ?? DateTimeOffset.UtcNow;
        command.Parameters.AddWithValue("@atomId", SqliteValueConverter.FormatGuid(atomId));
        command.Parameters.AddWithValue("@modelName", modelName.Trim());
        command.Parameters.AddWithValue("@dimensions", embedding.Length);
        command.Parameters.AddWithValue("@vectorBlob", SqliteValueConverter.EncodeEmbedding(embedding));
        command.Parameters.AddWithValue("@updatedAt", SqliteValueConverter.FormatTimestamp(now));

        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
            return Result.Success();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            return Result.Failure(Error.NotFound("atom_embedding.atom_not_found", $"ThoughtAtom '{atomId}' does not exist."));
        }
    }

    private static async Task UpsertLinkAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        AtomLink link,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO atom_links (id, source_atom_id, target_atom_id, link_type, confidence, created_at)
            VALUES (@id, @sourceAtomId, @targetAtomId, @linkType, @confidence, @createdAt)
            ON CONFLICT(source_atom_id, target_atom_id, link_type) DO UPDATE SET
                confidence = excluded.confidence;
            """;

        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(link.Id));
        command.Parameters.AddWithValue("@sourceAtomId", SqliteValueConverter.FormatGuid(link.SourceAtomId));
        command.Parameters.AddWithValue("@targetAtomId", SqliteValueConverter.FormatGuid(link.TargetAtomId));
        command.Parameters.AddWithValue("@linkType", (int)link.LinkType);
        command.Parameters.AddWithValue("@confidence", link.Confidence);
        command.Parameters.AddWithValue("@createdAt", SqliteValueConverter.FormatTimestamp(link.CreatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<IReadOnlyList<AtomLink>> ReadLinkListAsync(
        SqliteCommand command,
        CancellationToken cancellationToken)
    {
        List<AtomLink> links = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            links.Add(ThoughtAtomRowMapper.ReadLink(reader));
        }

        return links;
    }
}
