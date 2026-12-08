using Braindumper.Application.Abstractions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

internal sealed class BehavioralTraitAndEventStore
{
    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly IClock? _clock;

    public BehavioralTraitAndEventStore(SqliteConnectionFactory connectionFactory, IClock? clock)
    {
        _connectionFactory = connectionFactory;
        _clock = clock;
    }

    public async Task<CognitiveStateSnapshot> GetCurrentStateAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT energy_level, overload_score, focus_mode, updated_at, source
            FROM cognitive_states
            ORDER BY updated_at DESC, id DESC
            LIMIT 1;
            """;

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return CognitiveStateSnapshot.Default(_clock?.UtcNow ?? DateTimeOffset.UtcNow);
        }

        Result<CognitiveStateSnapshot> parsed = CognitiveStateSnapshot.Create(
            energyLevel: (EnergyLevel)reader.GetInt32(0),
            overloadScore: reader.GetDouble(1),
            focusMode: (FocusMode)reader.GetInt32(2),
            updatedAt: SqliteValueConverter.ParseTimestamp(reader.GetString(3)),
            source: (CognitiveStateSource)reader.GetInt32(4));

        return parsed.IsSuccess
            ? parsed.Value
            : CognitiveStateSnapshot.Default(_clock?.UtcNow ?? DateTimeOffset.UtcNow);
    }

    public async Task<Result> SaveCurrentStateAsync(
        CognitiveStateSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO cognitive_states (energy_level, overload_score, focus_mode, updated_at, source)
            VALUES (@energyLevel, @overloadScore, @focusMode, @updatedAt, @source);
            """;

        command.Parameters.AddWithValue("@energyLevel", (int)snapshot.EnergyLevel);
        command.Parameters.AddWithValue("@overloadScore", snapshot.OverloadScore);
        command.Parameters.AddWithValue("@focusMode", (int)snapshot.FocusMode);
        command.Parameters.AddWithValue("@updatedAt", SqliteValueConverter.FormatTimestamp(snapshot.UpdatedAt));
        command.Parameters.AddWithValue("@source", (int)snapshot.Source);

        await command.ExecuteNonQueryAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<IReadOnlyList<BehavioralTrait>> GetTraitsAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, trait_key, trait_value, confidence, evidence_summary, override_state, updated_at
            FROM inferred_traits
            ORDER BY trait_key ASC;
            """;

        List<BehavioralTrait> traits = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            traits.Add(ReadTrait(reader));
        }

        return traits;
    }

    public async Task<BehavioralTrait?> GetTraitByIdAsync(Guid traitId, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, trait_key, trait_value, confidence, evidence_summary, override_state, updated_at
            FROM inferred_traits
            WHERE id = @id
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(traitId));

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadTrait(reader) : null;
    }

    public async Task<BehavioralTrait?> GetTraitByKeyAsync(string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, trait_key, trait_value, confidence, evidence_summary, override_state, updated_at
            FROM inferred_traits
            WHERE trait_key = @key COLLATE NOCASE
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@key", key.Trim());

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadTrait(reader) : null;
    }

    public async Task<Result> UpsertTraitAsync(BehavioralTrait trait, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteTransaction transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await using SqliteCommand updateCommand = connection.CreateCommand();
        updateCommand.Transaction = transaction;
        updateCommand.CommandText = """
            UPDATE inferred_traits
            SET trait_value = @value,
                confidence = @confidence,
                evidence_summary = @evidence,
                override_state = @overrideState,
                updated_at = @updatedAt
            WHERE id = @id OR trait_key = @key COLLATE NOCASE;
            """;
        BindTraitParameters(updateCommand, trait);

        int updated = await updateCommand.ExecuteNonQueryAsync(cancellationToken);
        if (updated == 0)
        {
            await using SqliteCommand insertCommand = connection.CreateCommand();
            insertCommand.Transaction = transaction;
            insertCommand.CommandText = """
                INSERT INTO inferred_traits (
                    id, trait_key, trait_value, confidence, evidence_summary, override_state, updated_at
                )
                VALUES (
                    @id, @key, @value, @confidence, @evidence, @overrideState, @updatedAt
                );
                """;
            BindTraitParameters(insertCommand, trait);
            await insertCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> AppendEventAsync(BehavioralEvent behavioralEvent, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO behavioral_events (id, event_type, occurred_at, related_entity_id, payload_json)
            VALUES (@id, @eventType, @occurredAt, @relatedEntityId, @payloadJson);
            """;

        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(behavioralEvent.Id));
        command.Parameters.AddWithValue("@eventType", (int)behavioralEvent.EventType);
        command.Parameters.AddWithValue("@occurredAt", SqliteValueConverter.FormatTimestamp(behavioralEvent.OccurredAt));
        command.Parameters.AddWithValue("@relatedEntityId", SqliteValueConverter.FormatNullableGuid(behavioralEvent.RelatedEntityId));
        command.Parameters.AddWithValue("@payloadJson", behavioralEvent.PayloadJson);

        await command.ExecuteNonQueryAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<IReadOnlyList<BehavioralEvent>> GetRecentEventsAsync(
        DateTimeOffset since,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            return [];
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, event_type, occurred_at, related_entity_id, payload_json
            FROM behavioral_events
            WHERE occurred_at >= @since
            ORDER BY occurred_at DESC
            LIMIT @limit;
            """;
        command.Parameters.AddWithValue("@since", SqliteValueConverter.FormatTimestamp(since));
        command.Parameters.AddWithValue("@limit", limit);

        List<BehavioralEvent> events = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            events.Add(ReadEvent(reader));
        }

        return events;
    }

    private static void BindTraitParameters(SqliteCommand command, BehavioralTrait trait)
    {
        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(trait.Id));
        command.Parameters.AddWithValue("@key", trait.Key);
        command.Parameters.AddWithValue("@value", trait.Value);
        command.Parameters.AddWithValue("@confidence", trait.Confidence);
        command.Parameters.AddWithValue("@evidence", trait.EvidenceSummary);
        command.Parameters.AddWithValue("@overrideState", (int)trait.OverrideState);
        command.Parameters.AddWithValue("@updatedAt", SqliteValueConverter.FormatTimestamp(trait.UpdatedAt));
    }

    private static BehavioralTrait ReadTrait(SqliteDataReader reader) =>
        BehavioralTrait.Rehydrate(
            id: SqliteValueConverter.ParseGuid(reader.GetString(0)),
            key: reader.GetString(1),
            value: reader.GetString(2),
            confidence: reader.GetDouble(3),
            evidenceSummary: reader.GetString(4),
            overrideState: (TraitOverrideState)reader.GetInt32(5),
            updatedAt: SqliteValueConverter.ParseTimestamp(reader.GetString(6)));

    private static BehavioralEvent ReadEvent(SqliteDataReader reader) =>
        BehavioralEvent.Create(
            eventType: (BehavioralEventType)reader.GetInt32(1),
            occurredAt: SqliteValueConverter.ParseTimestamp(reader.GetString(2)),
            relatedEntityId: SqliteValueConverter.GetNullableGuid(reader, 3),
            payloadJson: reader.GetString(4),
            id: SqliteValueConverter.ParseGuid(reader.GetString(0))).Value;
}
