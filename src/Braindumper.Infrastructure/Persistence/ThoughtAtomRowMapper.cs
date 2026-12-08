using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

internal static class ThoughtAtomRowMapper
{
    public const string SelectColumns = """
        id,
        source_dump_id,
        kind,
        title,
        normalized_content,
        tags_json,
        emotional_valence,
        arousal,
        activation_friction,
        required_energy,
        urgency,
        due_at,
        micro_step,
        mnemonic_cue,
        lifecycle_state,
        defer_count,
        sm2_ease_factor,
        sm2_interval_days,
        sm2_repetitions,
        sm2_next_review_at,
        sm2_last_reviewed_at,
        vault_relative_path,
        vault_anchor_id,
        vault_content_hash,
        created_at,
        updated_at,
        completed_at,
        deferred_until
        """;

    public static void BindAtomParameters(SqliteCommand command, ThoughtAtom atom)
    {
        command.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(atom.Id));
        command.Parameters.AddWithValue("@sourceDumpId", SqliteValueConverter.FormatGuid(atom.SourceDumpId));
        command.Parameters.AddWithValue("@kind", (int)atom.Kind);
        command.Parameters.AddWithValue("@title", atom.Title);
        command.Parameters.AddWithValue("@normalizedContent", atom.NormalizedContent);
        command.Parameters.AddWithValue("@tagsJson", SqliteValueConverter.SerializeStringList(atom.Tags));
        command.Parameters.AddWithValue("@emotionalValence", atom.Metadata.EmotionalValence);
        command.Parameters.AddWithValue("@arousal", atom.Metadata.Arousal);
        command.Parameters.AddWithValue("@activationFriction", (int)atom.Metadata.ActivationFriction);
        command.Parameters.AddWithValue("@requiredEnergy", (int)atom.Metadata.RequiredEnergy);
        command.Parameters.AddWithValue("@urgency", (int)atom.Metadata.Urgency);
        command.Parameters.AddWithValue("@dueAt", SqliteValueConverter.FormatNullableTimestamp(atom.Metadata.DueAt));
        command.Parameters.AddWithValue("@microStep", SqliteValueConverter.ToDbValue(atom.Metadata.MicroStep));
        command.Parameters.AddWithValue("@mnemonicCue", SqliteValueConverter.ToDbValue(atom.Metadata.MnemonicCue));
        command.Parameters.AddWithValue("@lifecycleState", (int)atom.LifecycleState);
        command.Parameters.AddWithValue("@deferCount", atom.DeferCount);
        BindSpacedRepetitionParameters(command, atom.SpacedRepetition);
        BindVaultLocationParameters(command, atom.VaultLocation);
        command.Parameters.AddWithValue("@createdAt", SqliteValueConverter.FormatTimestamp(atom.CreatedAt));
        command.Parameters.AddWithValue("@updatedAt", SqliteValueConverter.FormatTimestamp(atom.UpdatedAt));
        command.Parameters.AddWithValue("@completedAt", SqliteValueConverter.FormatNullableTimestamp(atom.CompletedAt));
        command.Parameters.AddWithValue("@deferredUntil", SqliteValueConverter.FormatNullableTimestamp(atom.DeferredUntil));
    }

    public static ThoughtAtom ReadAtom(SqliteDataReader reader)
    {
        CognitiveMetadata metadata = ReadMetadata(reader);
        SpacedRepetitionState? sm2 = ReadSpacedRepetition(reader);
        VaultLocation? vaultLocation = ReadVaultLocation(reader);

        ThoughtAtomSnapshot snapshot = new(
            Id: SqliteValueConverter.ParseGuid(reader.GetString(0)),
            SourceDumpId: SqliteValueConverter.ParseGuid(reader.GetString(1)),
            Kind: (AtomKind)reader.GetInt32(2),
            Title: reader.GetString(3),
            NormalizedContent: reader.GetString(4),
            Tags: SqliteValueConverter.DeserializeStringList(reader.GetString(5)),
            Metadata: metadata,
            LifecycleState: (AtomLifecycleState)reader.GetInt32(14),
            DeferCount: reader.GetInt32(15),
            SpacedRepetition: sm2,
            VaultLocation: vaultLocation,
            CreatedAt: SqliteValueConverter.ParseTimestamp(reader.GetString(24)),
            UpdatedAt: SqliteValueConverter.ParseTimestamp(reader.GetString(25)),
            CompletedAt: SqliteValueConverter.GetNullableTimestamp(reader, 26),
            DeferredUntil: SqliteValueConverter.GetNullableTimestamp(reader, 27));

        return ThoughtAtom.Rehydrate(snapshot);
    }

    public static AtomLink ReadLink(SqliteDataReader reader)
    {
        Result<AtomLink> linkResult = AtomLink.Create(
            sourceAtomId: SqliteValueConverter.ParseGuid(reader.GetString(1)),
            targetAtomId: SqliteValueConverter.ParseGuid(reader.GetString(2)),
            linkType: (AtomLinkType)reader.GetInt32(3),
            confidence: reader.GetDouble(4),
            createdAt: SqliteValueConverter.ParseTimestamp(reader.GetString(5)),
            id: SqliteValueConverter.ParseGuid(reader.GetString(0)));

        return linkResult.Value;
    }

    private static void BindSpacedRepetitionParameters(SqliteCommand command, SpacedRepetitionState? sm2)
    {
        command.Parameters.AddWithValue("@sm2EaseFactor", sm2 is null ? DBNull.Value : sm2.EaseFactor);
        command.Parameters.AddWithValue("@sm2IntervalDays", sm2 is null ? DBNull.Value : sm2.IntervalDays);
        command.Parameters.AddWithValue("@sm2Repetitions", sm2 is null ? DBNull.Value : sm2.Repetitions);
        command.Parameters.AddWithValue("@sm2NextReviewAt", SqliteValueConverter.FormatNullableTimestamp(sm2?.NextReviewAt));
        command.Parameters.AddWithValue("@sm2LastReviewedAt", SqliteValueConverter.FormatNullableTimestamp(sm2?.LastReviewedAt));
    }

    private static void BindVaultLocationParameters(SqliteCommand command, VaultLocation? location)
    {
        command.Parameters.AddWithValue("@vaultPath", SqliteValueConverter.ToDbValue(location?.RelativePath));
        command.Parameters.AddWithValue("@vaultAnchorId", SqliteValueConverter.ToDbValue(location?.AnchorId));
        command.Parameters.AddWithValue("@vaultContentHash", SqliteValueConverter.ToDbValue(location?.ContentHash));
    }

    private static CognitiveMetadata ReadMetadata(SqliteDataReader reader)
    {
        Result<CognitiveMetadata> result = CognitiveMetadata.Create(
            emotionalValence: reader.GetDouble(6),
            arousal: reader.GetDouble(7),
            activationFriction: (ActivationFriction)reader.GetInt32(8),
            requiredEnergy: (EnergyLevel)reader.GetInt32(9),
            urgency: (UrgencyLevel)reader.GetInt32(10),
            dueAt: SqliteValueConverter.GetNullableTimestamp(reader, 11),
            microStep: SqliteValueConverter.GetNullableString(reader, 12),
            mnemonicCue: SqliteValueConverter.GetNullableString(reader, 13));

        return result.IsSuccess ? result.Value : CognitiveMetadata.Neutral;
    }

    private static SpacedRepetitionState? ReadSpacedRepetition(SqliteDataReader reader)
    {
        double? easeFactor = SqliteValueConverter.GetNullableDouble(reader, 16);
        int? intervalDays = SqliteValueConverter.GetNullableInt32(reader, 17);
        int? repetitions = SqliteValueConverter.GetNullableInt32(reader, 18);
        DateTimeOffset? nextReviewAt = SqliteValueConverter.GetNullableTimestamp(reader, 19);
        DateTimeOffset? lastReviewedAt = SqliteValueConverter.GetNullableTimestamp(reader, 20);

        if (!easeFactor.HasValue || !intervalDays.HasValue || !repetitions.HasValue || !nextReviewAt.HasValue)
        {
            return null;
        }

        Result<SpacedRepetitionState> result = SpacedRepetitionState.Rehydrate(
            easeFactor.Value,
            intervalDays.Value,
            repetitions.Value,
            nextReviewAt.Value,
            lastReviewedAt);

        return result.IsSuccess ? result.Value : null;
    }

    private static VaultLocation? ReadVaultLocation(SqliteDataReader reader)
    {
        string? relativePath = SqliteValueConverter.GetNullableString(reader, 21);
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        Result<VaultLocation> result = VaultLocation.Create(
            relativePath,
            SqliteValueConverter.GetNullableString(reader, 22),
            SqliteValueConverter.GetNullableString(reader, 23));

        return result.IsSuccess ? result.Value : null;
    }
}
