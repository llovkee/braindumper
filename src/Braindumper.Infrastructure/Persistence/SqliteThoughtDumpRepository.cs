using System.Globalization;
using Braindumper.Application.Abstractions;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

public sealed class SqliteThoughtDumpRepository : IThoughtDumpRepository
{
    private const int SqliteConstraintErrorCode = 19;

    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteThoughtDumpRepository(SqliteConnectionFactory connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        _connectionFactory = connectionFactory;
    }

    public async Task<Result<ThoughtDump>> AddAsync(ThoughtDump dump, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dump);

        if (!string.IsNullOrWhiteSpace(dump.ClientGeneratedId))
        {
            ThoughtDump? existing = await GetByClientGeneratedIdAsync(dump.ClientGeneratedId, cancellationToken);
            if (existing is not null)
            {
                return Result<ThoughtDump>.Success(existing);
            }
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        try
        {
            await InsertDumpAsync(connection, dump, cancellationToken);
            return Result<ThoughtDump>.Success(dump);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            return await HandleInsertConstraintAsync(dump, cancellationToken);
        }
    }

    public async Task<ThoughtDump?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {ThoughtDumpRowMapper.SelectColumns} FROM thought_dumps WHERE id = @id LIMIT 1;";
        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(id));

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ThoughtDumpRowMapper.ReadDump(reader) : null;
    }

    public async Task<ThoughtDump?> GetByClientGeneratedIdAsync(
        string clientGeneratedId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clientGeneratedId))
        {
            return null;
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {ThoughtDumpRowMapper.SelectColumns}
            FROM thought_dumps
            WHERE client_generated_id = @clientId
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@clientId", clientGeneratedId.Trim());

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ThoughtDumpRowMapper.ReadDump(reader) : null;
    }

    public async Task<IReadOnlyList<ThoughtDump>> GetPendingForRecoveryAsync(
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return [];
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteTransaction transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await ResetInFlightDumpsToQueuedAsync(connection, transaction, cancellationToken);
        IReadOnlyList<ThoughtDump> pending = await QueryQueuedDumpsAsync(connection, transaction, limit, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return pending;
    }

    public async Task<IReadOnlyList<ThoughtDump>> GetRecentAsync(
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return [];
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {ThoughtDumpRowMapper.SelectColumns}
            FROM thought_dumps
            ORDER BY captured_at DESC
            LIMIT @limit;
            """;
        command.Parameters.AddWithValue("@limit", limit);

        return await ThoughtDumpRowMapper.ReadDumpListAsync(command, cancellationToken);
    }

    public async Task<Result> UpdateAsync(ThoughtDump dump, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dump);

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            UPDATE thought_dumps
            SET status = @status,
                retry_count = @retryCount,
                error_message = @errorMessage,
                processed_at = @processedAt
            WHERE id = @id;
            """;

        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(dump.Id));
        command.Parameters.AddWithValue("@status", (int)dump.Status);
        command.Parameters.AddWithValue("@retryCount", dump.RetryCount);
        command.Parameters.AddWithValue("@errorMessage", SqliteValueConverter.ToDbValue(dump.ErrorMessage));
        command.Parameters.AddWithValue("@processedAt", SqliteValueConverter.FormatNullableTimestamp(dump.ProcessedAt));

        int affected = await command.ExecuteNonQueryAsync(cancellationToken);
        return affected > 0
            ? Result.Success()
            : Result.Failure(Error.NotFound("thought_dump.not_found", $"Nie znaleziono zrzutu myśli '{dump.Id}'."));
    }

    public async Task<int> CountProcessedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
            FROM thought_dumps
            WHERE status = @status
              AND processed_at IS NOT NULL
              AND processed_at >= @since;
            """;
        command.Parameters.AddWithValue("@status", (int)DumpStatus.Processed);
        command.Parameters.AddWithValue("@since", SqliteValueConverter.FormatTimestamp(since));

        object? scalar = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(scalar, CultureInfo.InvariantCulture);
    }

    private async Task<Result<ThoughtDump>> HandleInsertConstraintAsync(
        ThoughtDump dump,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(dump.ClientGeneratedId))
        {
            ThoughtDump? existing = await GetByClientGeneratedIdAsync(dump.ClientGeneratedId, cancellationToken);
            if (existing is not null)
            {
                return Result<ThoughtDump>.Success(existing);
            }
        }

        return Result<ThoughtDump>.Failure(
            Error.Conflict("thought_dump.duplicate_id", $"Zrzut myśli '{dump.Id}' już istnieje."));
    }

    private static async Task InsertDumpAsync(
        SqliteConnection connection,
        ThoughtDump dump,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO thought_dumps (
                id, client_generated_id, raw_content, captured_at, source_channel,
                optional_self_reported_state, status, retry_count, error_message, processed_at
            )
            VALUES (
                @id, @clientId, @rawContent, @capturedAt, @sourceChannel,
                @selfState, @status, @retryCount, @errorMessage, @processedAt
            );
            """;

        ThoughtDumpRowMapper.BindInsertParameters(command, dump);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ResetInFlightDumpsToQueuedAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE thought_dumps
            SET status = @queued
            WHERE status = @processing;
            """;
        command.Parameters.AddWithValue("@queued", (int)DumpStatus.Queued);
        command.Parameters.AddWithValue("@processing", (int)DumpStatus.Processing);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<IReadOnlyList<ThoughtDump>> QueryQueuedDumpsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        int limit,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            SELECT {ThoughtDumpRowMapper.SelectColumns}
            FROM thought_dumps
            WHERE status = @queued
            ORDER BY captured_at ASC
            LIMIT @limit;
            """;
        command.Parameters.AddWithValue("@queued", (int)DumpStatus.Queued);
        command.Parameters.AddWithValue("@limit", limit);

        return await ThoughtDumpRowMapper.ReadDumpListAsync(command, cancellationToken);
    }
}
