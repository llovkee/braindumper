using Braindumper.Application.Abstractions;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

internal sealed class AutonomyPolicyStore
{
    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly IClock? _clock;

    public AutonomyPolicyStore(SqliteConnectionFactory connectionFactory, IClock? clock)
    {
        _connectionFactory = connectionFactory;
        _clock = clock;
    }

    public async Task<IReadOnlyList<AutonomyPolicy>> GetAllAsync(CancellationToken cancellationToken)
    {
        Dictionary<ActionType, AutonomyPolicy> persisted = [];

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT action_type, level, updated_at, approval_count, rejection_count, suggested_upgrade_available
            FROM autonomy_policies
            ORDER BY action_type ASC;
            """;

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            AutonomyPolicy policy = ReadPolicy(reader);
            persisted[policy.ActionType] = policy;
        }

        DateTimeOffset now = _clock?.UtcNow ?? DateTimeOffset.UtcNow;
        List<AutonomyPolicy> result = [];
        foreach (ActionType actionType in Enum.GetValues<ActionType>())
        {
            result.Add(persisted.TryGetValue(actionType, out AutonomyPolicy? stored)
                ? stored
                : AutonomyPolicy.CreateDefault(actionType, now));
        }

        return result;
    }

    public async Task<AutonomyPolicy> GetAsync(ActionType actionType, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT action_type, level, updated_at, approval_count, rejection_count, suggested_upgrade_available
            FROM autonomy_policies
            WHERE action_type = @actionType
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@actionType", (int)actionType);

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? ReadPolicy(reader)
            : AutonomyPolicy.CreateDefault(actionType, _clock?.UtcNow ?? DateTimeOffset.UtcNow);
    }

    public async Task<Result> UpsertAsync(AutonomyPolicy policy, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO autonomy_policies (
                action_type, level, updated_at, approval_count, rejection_count, suggested_upgrade_available
            )
            VALUES (
                @actionType, @level, @updatedAt, @approvalCount, @rejectionCount, @suggestedUpgradeAvailable
            )
            ON CONFLICT(action_type) DO UPDATE SET
                level = excluded.level,
                updated_at = excluded.updated_at,
                approval_count = excluded.approval_count,
                rejection_count = excluded.rejection_count,
                suggested_upgrade_available = excluded.suggested_upgrade_available;
            """;

        command.Parameters.AddWithValue("@actionType", (int)policy.ActionType);
        command.Parameters.AddWithValue("@level", (int)policy.Level);
        command.Parameters.AddWithValue("@updatedAt", SqliteValueConverter.FormatTimestamp(policy.UpdatedAt));
        command.Parameters.AddWithValue("@approvalCount", policy.ApprovalCount);
        command.Parameters.AddWithValue("@rejectionCount", policy.RejectionCount);
        command.Parameters.AddWithValue("@suggestedUpgradeAvailable", policy.SuggestedUpgradeAvailable ? 1 : 0);

        await command.ExecuteNonQueryAsync(cancellationToken);
        return Result.Success();
    }

    private static AutonomyPolicy ReadPolicy(SqliteDataReader reader) =>
        AutonomyPolicy.Rehydrate(
            actionType: (ActionType)reader.GetInt32(0),
            level: (AutonomyLevel)reader.GetInt32(1),
            updatedAt: SqliteValueConverter.ParseTimestamp(reader.GetString(2)),
            approvalCount: reader.GetInt32(3),
            rejectionCount: reader.GetInt32(4),
            suggestedUpgradeAvailable: reader.GetInt32(5) != 0);
}
