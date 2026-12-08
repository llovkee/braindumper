using Braindumper.Domain.Thoughts;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

internal static class ThoughtDumpRowMapper
{
    public const string SelectColumns = """
        id,
        client_generated_id,
        raw_content,
        captured_at,
        source_channel,
        optional_self_reported_state,
        status,
        retry_count,
        error_message,
        processed_at
        """;

    public static void BindInsertParameters(SqliteCommand command, ThoughtDump dump)
    {
        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(dump.Id));
        command.Parameters.AddWithValue("@clientId", SqliteValueConverter.ToDbValue(dump.ClientGeneratedId));
        command.Parameters.AddWithValue("@rawContent", dump.RawContent);
        command.Parameters.AddWithValue("@capturedAt", SqliteValueConverter.FormatTimestamp(dump.CapturedAt));
        command.Parameters.AddWithValue("@sourceChannel", dump.SourceChannel);
        command.Parameters.AddWithValue(
            "@selfState",
            dump.OptionalSelfReportedState.HasValue ? (int)dump.OptionalSelfReportedState.Value : DBNull.Value);
        command.Parameters.AddWithValue("@status", (int)dump.Status);
        command.Parameters.AddWithValue("@retryCount", dump.RetryCount);
        command.Parameters.AddWithValue("@errorMessage", SqliteValueConverter.ToDbValue(dump.ErrorMessage));
        command.Parameters.AddWithValue("@processedAt", SqliteValueConverter.FormatNullableTimestamp(dump.ProcessedAt));
    }

    public static ThoughtDump ReadDump(SqliteDataReader reader)
    {
        int? rawState = SqliteValueConverter.GetNullableInt32(reader, 5);
        EnergyLevel? selfState = rawState.HasValue ? (EnergyLevel)rawState.Value : null;

        return ThoughtDump.Rehydrate(
            id: SqliteValueConverter.ParseGuid(reader.GetString(0)),
            clientGeneratedId: SqliteValueConverter.GetNullableString(reader, 1),
            rawContent: reader.GetString(2),
            capturedAt: SqliteValueConverter.ParseTimestamp(reader.GetString(3)),
            sourceChannel: reader.GetString(4),
            optionalSelfReportedState: selfState,
            status: (DumpStatus)reader.GetInt32(6),
            retryCount: reader.GetInt32(7),
            errorMessage: SqliteValueConverter.GetNullableString(reader, 8),
            processedAt: SqliteValueConverter.GetNullableTimestamp(reader, 9));
    }

    public static async Task<IReadOnlyList<ThoughtDump>> ReadDumpListAsync(
        SqliteCommand command,
        CancellationToken cancellationToken)
    {
        List<ThoughtDump> dumps = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            dumps.Add(ReadDump(reader));
        }

        return dumps;
    }
}
