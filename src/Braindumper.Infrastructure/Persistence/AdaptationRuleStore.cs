using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

internal sealed class AdaptationRuleStore
{
    private const int SqliteConstraintErrorCode = 19;

    private const string RuleColumns = """
        id, name, trigger_description, instructions, version, is_enabled, created_at, updated_at, approved_at
        """;

    private readonly SqliteConnectionFactory _connectionFactory;

    public AdaptationRuleStore(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<AdaptationRule>> GetRulesAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {RuleColumns} FROM adaptation_rules ORDER BY name ASC;";

        List<AdaptationRule> rules = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rules.Add(ReadRule(reader));
        }

        return rules;
    }

    public async Task<AdaptationRule?> GetRuleByIdAsync(Guid ruleId, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {RuleColumns} FROM adaptation_rules WHERE id = @id LIMIT 1;";
        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(ruleId));

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadRule(reader) : null;
    }

    public async Task<AdaptationRule?> GetRuleByNameAsync(string name, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {RuleColumns} FROM adaptation_rules WHERE name = @name COLLATE NOCASE LIMIT 1;";
        command.Parameters.AddWithValue("@name", name.Trim());

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadRule(reader) : null;
    }

    public async Task<IReadOnlyList<AdaptationRuleVersion>> GetRuleVersionsAsync(
        Guid ruleId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, rule_id, version, name, trigger_description, instructions, change_summary, created_at, approved_by_user
            FROM adaptation_rule_versions
            WHERE rule_id = @ruleId
            ORDER BY version ASC;
            """;
        command.Parameters.AddWithValue("@ruleId", SqliteValueConverter.FormatGuid(ruleId));

        List<AdaptationRuleVersion> versions = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            versions.Add(ReadRuleVersion(reader));
        }

        return versions;
    }

    public async Task<Result> SaveRuleWithVersionAsync(
        AdaptationRule rule,
        AdaptationRuleVersion version,
        CancellationToken cancellationToken)
    {
        if (rule.Id != version.RuleId)
        {
            return Result.Failure(
                Error.Validation("adaptation_rule.version_mismatch", "Identyfikator reguły w wersji nie zgadza się z identyfikatorem reguły."));
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteTransaction transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            await UpsertRuleRowAsync(connection, transaction, rule, cancellationToken);
            await InsertRuleVersionRowAsync(connection, transaction, version, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure(Error.Conflict("adaptation_rule.constraint_violation", ex.Message));
        }
    }

    private static async Task UpsertRuleRowAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        AdaptationRule rule,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO adaptation_rules (
                id, name, trigger_description, instructions, version, is_enabled, created_at, updated_at, approved_at
            )
            VALUES (
                @id, @name, @triggerDescription, @instructions, @version, @isEnabled, @createdAt, @updatedAt, @approvedAt
            )
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                trigger_description = excluded.trigger_description,
                instructions = excluded.instructions,
                version = excluded.version,
                is_enabled = excluded.is_enabled,
                updated_at = excluded.updated_at,
                approved_at = excluded.approved_at;
            """;

        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(rule.Id));
        command.Parameters.AddWithValue("@name", rule.Name);
        command.Parameters.AddWithValue("@triggerDescription", rule.TriggerDescription);
        command.Parameters.AddWithValue("@instructions", rule.Instructions);
        command.Parameters.AddWithValue("@version", rule.Version);
        command.Parameters.AddWithValue("@isEnabled", rule.IsEnabled ? 1 : 0);
        command.Parameters.AddWithValue("@createdAt", SqliteValueConverter.FormatTimestamp(rule.CreatedAt));
        command.Parameters.AddWithValue("@updatedAt", SqliteValueConverter.FormatTimestamp(rule.UpdatedAt));
        command.Parameters.AddWithValue("@approvedAt", SqliteValueConverter.FormatNullableTimestamp(rule.ApprovedAt));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertRuleVersionRowAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        AdaptationRuleVersion version,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO adaptation_rule_versions (
                id, rule_id, version, name, trigger_description, instructions, change_summary, created_at, approved_by_user
            )
            VALUES (
                @id, @ruleId, @version, @name, @triggerDescription, @instructions, @changeSummary, @createdAt, @approvedByUser
            );
            """;

        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(version.Id));
        command.Parameters.AddWithValue("@ruleId", SqliteValueConverter.FormatGuid(version.RuleId));
        command.Parameters.AddWithValue("@version", version.Version);
        command.Parameters.AddWithValue("@name", version.Name);
        command.Parameters.AddWithValue("@triggerDescription", version.TriggerDescription);
        command.Parameters.AddWithValue("@instructions", version.Instructions);
        command.Parameters.AddWithValue("@changeSummary", version.ChangeSummary);
        command.Parameters.AddWithValue("@createdAt", SqliteValueConverter.FormatTimestamp(version.CreatedAt));
        command.Parameters.AddWithValue("@approvedByUser", version.ApprovedByUser ? 1 : 0);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static AdaptationRule ReadRule(SqliteDataReader reader) =>
        AdaptationRule.Rehydrate(
            id: SqliteValueConverter.ParseGuid(reader.GetString(0)),
            name: reader.GetString(1),
            triggerDescription: reader.GetString(2),
            instructions: reader.GetString(3),
            version: reader.GetInt32(4),
            isEnabled: reader.GetInt32(5) != 0,
            createdAt: SqliteValueConverter.ParseTimestamp(reader.GetString(6)),
            updatedAt: SqliteValueConverter.ParseTimestamp(reader.GetString(7)),
            approvedAt: SqliteValueConverter.GetNullableTimestamp(reader, 8));

    private static AdaptationRuleVersion ReadRuleVersion(SqliteDataReader reader) =>
        AdaptationRuleVersion.Create(
            ruleId: SqliteValueConverter.ParseGuid(reader.GetString(1)),
            version: reader.GetInt32(2),
            name: reader.GetString(3),
            triggerDescription: reader.GetString(4),
            instructions: reader.GetString(5),
            changeSummary: reader.GetString(6),
            createdAt: SqliteValueConverter.ParseTimestamp(reader.GetString(7)),
            approvedByUser: reader.GetInt32(8) != 0,
            id: SqliteValueConverter.ParseGuid(reader.GetString(0))).Value;
}
