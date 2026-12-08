using System.Globalization;
using Braindumper.Application.Abstractions;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

public sealed class SqliteThoughtAtomRepository : IThoughtAtomRepository
{
    private const int SqliteConstraintErrorCode = 19;

    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly AtomLinkAndEmbeddingStore _linkAndEmbeddingStore;

    public SqliteThoughtAtomRepository(
        SqliteConnectionFactory connectionFactory,
        IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        _connectionFactory = connectionFactory;
        _linkAndEmbeddingStore = new AtomLinkAndEmbeddingStore(connectionFactory, clock);
    }

    public async Task<Result> UpsertAsync(ThoughtAtom atom, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(atom);

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO thought_atoms (
                id, source_dump_id, kind, title, normalized_content, tags_json,
                emotional_valence, arousal, activation_friction, required_energy, urgency,
                due_at, micro_step, mnemonic_cue, lifecycle_state, defer_count,
                sm2_ease_factor, sm2_interval_days, sm2_repetitions, sm2_next_review_at, sm2_last_reviewed_at,
                vault_relative_path, vault_anchor_id, vault_content_hash,
                created_at, updated_at, completed_at, deferred_until
            )
            VALUES (
                @id, @sourceDumpId, @kind, @title, @normalizedContent, @tagsJson,
                @emotionalValence, @arousal, @activationFriction, @requiredEnergy, @urgency,
                @dueAt, @microStep, @mnemonicCue, @lifecycleState, @deferCount,
                @sm2EaseFactor, @sm2IntervalDays, @sm2Repetitions, @sm2NextReviewAt, @sm2LastReviewedAt,
                @vaultPath, @vaultAnchorId, @vaultContentHash,
                @createdAt, @updatedAt, @completedAt, @deferredUntil
            )
            ON CONFLICT(id) DO UPDATE SET
                title = excluded.title,
                normalized_content = excluded.normalized_content,
                tags_json = excluded.tags_json,
                emotional_valence = excluded.emotional_valence,
                arousal = excluded.arousal,
                activation_friction = excluded.activation_friction,
                required_energy = excluded.required_energy,
                urgency = excluded.urgency,
                due_at = excluded.due_at,
                micro_step = excluded.micro_step,
                mnemonic_cue = excluded.mnemonic_cue,
                lifecycle_state = excluded.lifecycle_state,
                defer_count = excluded.defer_count,
                sm2_ease_factor = excluded.sm2_ease_factor,
                sm2_interval_days = excluded.sm2_interval_days,
                sm2_repetitions = excluded.sm2_repetitions,
                sm2_next_review_at = excluded.sm2_next_review_at,
                sm2_last_reviewed_at = excluded.sm2_last_reviewed_at,
                vault_relative_path = excluded.vault_relative_path,
                vault_anchor_id = excluded.vault_anchor_id,
                vault_content_hash = excluded.vault_content_hash,
                updated_at = excluded.updated_at,
                completed_at = excluded.completed_at,
                deferred_until = excluded.deferred_until;
            """;

        ThoughtAtomRowMapper.BindAtomParameters(command, atom);

        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
            return Result.Success();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
        {
            return Result.Failure(Error.Conflict("thought_atom.constraint_violation", ex.Message));
        }
    }

    public async Task<ThoughtAtom?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {ThoughtAtomRowMapper.SelectColumns} FROM thought_atoms WHERE id = @id LIMIT 1;";
        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(id));

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ThoughtAtomRowMapper.ReadAtom(reader) : null;
    }

    public async Task<IReadOnlyList<ThoughtAtom>> GetByDumpIdAsync(Guid dumpId, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {ThoughtAtomRowMapper.SelectColumns}
            FROM thought_atoms
            WHERE source_dump_id = @dumpId
            ORDER BY created_at ASC;
            """;
        command.Parameters.AddWithValue("@dumpId", SqliteValueConverter.FormatGuid(dumpId));

        return await ReadAtomListAsync(command, cancellationToken);
    }

    public Task<IReadOnlyList<ThoughtAtom>> GetActiveAsync(CancellationToken cancellationToken = default) =>
        GetByLifecycleStatesAsync([AtomLifecycleState.Active], limit: 1000, cancellationToken);

    public async Task<IReadOnlyList<ThoughtAtom>> GetByLifecycleStatesAsync(
        IReadOnlyCollection<AtomLifecycleState> states,
        int limit = 200,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(states);
        if (states.Count == 0 || limit <= 0)
        {
            return [];
        }

        AtomLifecycleState[] distinctStates = states.Distinct().ToArray();
        string[] paramNames = Enumerable.Range(0, distinctStates.Length)
            .Select(i => string.Create(CultureInfo.InvariantCulture, $"@state{i}"))
            .ToArray();

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {ThoughtAtomRowMapper.SelectColumns}
            FROM thought_atoms
            WHERE lifecycle_state IN ({string.Join(", ", paramNames)})
            ORDER BY updated_at DESC
            LIMIT @limit;
            """;

        for (int i = 0; i < distinctStates.Length; i++)
        {
            command.Parameters.AddWithValue(paramNames[i], (int)distinctStates[i]);
        }

        command.Parameters.AddWithValue("@limit", limit);
        return await ReadAtomListAsync(command, cancellationToken);
    }

    public async Task<IReadOnlyList<ThoughtAtom>> GetDueForReviewAsync(
        DateTimeOffset asOf,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return [];
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {ThoughtAtomRowMapper.SelectColumns}
            FROM thought_atoms
            WHERE lifecycle_state = @active
              AND sm2_next_review_at IS NOT NULL
              AND sm2_next_review_at <= @asOf
            ORDER BY sm2_next_review_at ASC
            LIMIT @limit;
            """;
        command.Parameters.AddWithValue("@active", (int)AtomLifecycleState.Active);
        command.Parameters.AddWithValue("@asOf", SqliteValueConverter.FormatTimestamp(asOf));
        command.Parameters.AddWithValue("@limit", limit);

        return await ReadAtomListAsync(command, cancellationToken);
    }

    public Task<Result> AddLinksAsync(IReadOnlyList<AtomLink> links, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(links);
        return _linkAndEmbeddingStore.AddLinksAsync(links, cancellationToken);
    }

    public Task<IReadOnlyList<AtomLink>> GetLinksForAtomAsync(Guid atomId, CancellationToken cancellationToken = default) =>
        _linkAndEmbeddingStore.GetLinksForAtomAsync(atomId, cancellationToken);

    public Task<IReadOnlyList<AtomLink>> GetAllLinksAsync(int limit = 500, CancellationToken cancellationToken = default) =>
        _linkAndEmbeddingStore.GetAllLinksAsync(limit, cancellationToken);

    public Task<Result> UpsertEmbeddingAsync(
        Guid atomId,
        float[] embedding,
        string modelName,
        CancellationToken cancellationToken = default) =>
        _linkAndEmbeddingStore.UpsertEmbeddingAsync(atomId, embedding, modelName, cancellationToken);

    private static async Task<IReadOnlyList<ThoughtAtom>> ReadAtomListAsync(
        SqliteCommand command,
        CancellationToken cancellationToken)
    {
        List<ThoughtAtom> atoms = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            atoms.Add(ThoughtAtomRowMapper.ReadAtom(reader));
        }

        return atoms;
    }
}
