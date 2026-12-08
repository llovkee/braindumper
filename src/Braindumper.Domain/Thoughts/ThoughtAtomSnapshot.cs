namespace Braindumper.Domain.Thoughts;

public sealed record ThoughtAtomSnapshot(
    Guid Id,
    Guid SourceDumpId,
    AtomKind Kind,
    string Title,
    string NormalizedContent,
    IReadOnlyList<string> Tags,
    CognitiveMetadata Metadata,
    AtomLifecycleState LifecycleState,
    int DeferCount,
    SpacedRepetitionState? SpacedRepetition,
    VaultLocation? VaultLocation,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? DeferredUntil);
