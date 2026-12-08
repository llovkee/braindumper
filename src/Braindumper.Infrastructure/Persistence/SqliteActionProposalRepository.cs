using Braindumper.Application.Abstractions;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

public sealed class SqliteActionProposalRepository : IActionProposalRepository
{
    private const int SqliteConstraintErrorCode = 19;

    private const string SelectColumns = """
        id,
        source_atom_id,
        action_type,
        effective_autonomy,
        status,
        payload_json,
        human_summary,
        diff_preview,
        reason,
        execution_result_json,
        error_message,
        created_at,
        resolved_at,
        executed_at
        """;

    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteActionProposalRepository(SqliteConnectionFactory connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        _connectionFactory = connectionFactory;
    }

    public async Task<Result> AddAsync(ActionProposal proposal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO action_proposals (
                id, source_atom_id, action_type, effective_autonomy, status,
                payload_json, human_summary, diff_preview, reason,
                execution_result_json, error_message, created_at, resolved_at, executed_at
            )
            VALUES (
                @id, @sourceAtomId, @actionType, @effectiveAutonomy, @status,
                @payloadJson, @humanSummary, @diffPreview, @reason,
                @executionResultJson, @errorMessage, @createdAt, @resolvedAt, @executedAt
            );
            """;

        BindInsertParameters(command, proposal);

        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
            return Result.Success();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            return Result.Failure(Error.Conflict("action_proposal.constraint_violation", ex.Message));
        }
    }

    public async Task<ActionProposal?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {SelectColumns} FROM action_proposals WHERE id = @id LIMIT 1;";
        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(id));

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadProposal(reader) : null;
    }

    public async Task<IReadOnlyList<ActionProposal>> GetByStatusAsync(
        ActionProposalStatus? status = null,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return [];
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();

        if (status.HasValue)
        {
            command.CommandText = $"""
                SELECT {SelectColumns}
                FROM action_proposals
                WHERE status = @status
                ORDER BY created_at DESC
                LIMIT @limit;
                """;
            command.Parameters.AddWithValue("@status", (int)status.Value);
        }
        else
        {
            command.CommandText = $"""
                SELECT {SelectColumns}
                FROM action_proposals
                ORDER BY created_at DESC
                LIMIT @limit;
                """;
        }

        command.Parameters.AddWithValue("@limit", limit);
        return await ReadProposalListAsync(command, cancellationToken);
    }

    public async Task<IReadOnlyList<ActionProposal>> GetByAtomIdAsync(
        Guid atomId,
        CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {SelectColumns}
            FROM action_proposals
            WHERE source_atom_id = @atomId
            ORDER BY created_at DESC;
            """;
        command.Parameters.AddWithValue("@atomId", SqliteValueConverter.FormatGuid(atomId));

        return await ReadProposalListAsync(command, cancellationToken);
    }

    public async Task<Result> UpdateAsync(ActionProposal proposal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            UPDATE action_proposals
            SET status = @status,
                execution_result_json = @executionResultJson,
                error_message = @errorMessage,
                resolved_at = @resolvedAt,
                executed_at = @executedAt
            WHERE id = @id;
            """;

        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(proposal.Id));
        command.Parameters.AddWithValue("@status", (int)proposal.Status);
        command.Parameters.AddWithValue("@executionResultJson", SqliteValueConverter.ToDbValue(proposal.ExecutionResultJson));
        command.Parameters.AddWithValue("@errorMessage", SqliteValueConverter.ToDbValue(proposal.ErrorMessage));
        command.Parameters.AddWithValue("@resolvedAt", SqliteValueConverter.FormatNullableTimestamp(proposal.ResolvedAt));
        command.Parameters.AddWithValue("@executedAt", SqliteValueConverter.FormatNullableTimestamp(proposal.ExecutedAt));

        int affected = await command.ExecuteNonQueryAsync(cancellationToken);
        return affected > 0
            ? Result.Success()
            : Result.Failure(Error.NotFound("action_proposal.not_found", $"Nie znaleziono propozycji akcji '{proposal.Id}'."));
    }

    private static void BindInsertParameters(SqliteCommand command, ActionProposal proposal)
    {
        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(proposal.Id));
        command.Parameters.AddWithValue("@sourceAtomId", SqliteValueConverter.FormatNullableGuid(proposal.SourceAtomId));
        command.Parameters.AddWithValue("@actionType", (int)proposal.ActionType);
        command.Parameters.AddWithValue("@effectiveAutonomy", (int)proposal.EffectiveAutonomy);
        command.Parameters.AddWithValue("@status", (int)proposal.Status);
        command.Parameters.AddWithValue("@payloadJson", proposal.PayloadJson);
        command.Parameters.AddWithValue("@humanSummary", proposal.HumanSummary);
        command.Parameters.AddWithValue("@diffPreview", SqliteValueConverter.ToDbValue(proposal.DiffPreview));
        command.Parameters.AddWithValue("@reason", proposal.Reason);
        command.Parameters.AddWithValue("@executionResultJson", SqliteValueConverter.ToDbValue(proposal.ExecutionResultJson));
        command.Parameters.AddWithValue("@errorMessage", SqliteValueConverter.ToDbValue(proposal.ErrorMessage));
        command.Parameters.AddWithValue("@createdAt", SqliteValueConverter.FormatTimestamp(proposal.CreatedAt));
        command.Parameters.AddWithValue("@resolvedAt", SqliteValueConverter.FormatNullableTimestamp(proposal.ResolvedAt));
        command.Parameters.AddWithValue("@executedAt", SqliteValueConverter.FormatNullableTimestamp(proposal.ExecutedAt));
    }

    private static async Task<IReadOnlyList<ActionProposal>> ReadProposalListAsync(
        SqliteCommand command,
        CancellationToken cancellationToken)
    {
        List<ActionProposal> proposals = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            proposals.Add(ReadProposal(reader));
        }

        return proposals;
    }

    private static ActionProposal ReadProposal(SqliteDataReader reader) =>
        ActionProposal.Rehydrate(
            id: SqliteValueConverter.ParseGuid(reader.GetString(0)),
            sourceAtomId: SqliteValueConverter.GetNullableGuid(reader, 1),
            actionType: (ActionType)reader.GetInt32(2),
            effectiveAutonomy: (AutonomyLevel)reader.GetInt32(3),
            status: (ActionProposalStatus)reader.GetInt32(4),
            payloadJson: reader.GetString(5),
            humanSummary: reader.GetString(6),
            diffPreview: SqliteValueConverter.GetNullableString(reader, 7),
            reason: reader.GetString(8),
            executionResultJson: SqliteValueConverter.GetNullableString(reader, 9),
            errorMessage: SqliteValueConverter.GetNullableString(reader, 10),
            createdAt: SqliteValueConverter.ParseTimestamp(reader.GetString(11)),
            resolvedAt: SqliteValueConverter.GetNullableTimestamp(reader, 12),
            executedAt: SqliteValueConverter.GetNullableTimestamp(reader, 13));
}
