using Braindumper.Domain.Common;

namespace Braindumper.Domain.Thoughts;

public sealed class ThoughtAtom
{
    public const int AvoidanceDeferThreshold = 3;

    private readonly List<string> _tags;

    private ThoughtAtom(ThoughtAtomSnapshot snapshot, List<string> normalizedTags)
    {
        Id = snapshot.Id;
        SourceDumpId = snapshot.SourceDumpId;
        Kind = snapshot.Kind;
        Title = snapshot.Title;
        NormalizedContent = snapshot.NormalizedContent;
        _tags = normalizedTags;
        Metadata = snapshot.Metadata;
        LifecycleState = snapshot.LifecycleState;
        DeferCount = snapshot.DeferCount;
        SpacedRepetition = snapshot.SpacedRepetition;
        VaultLocation = snapshot.VaultLocation;
        CreatedAt = snapshot.CreatedAt;
        UpdatedAt = snapshot.UpdatedAt;
        CompletedAt = snapshot.CompletedAt;
        DeferredUntil = snapshot.DeferredUntil;
    }

    public Guid Id { get; }
    public Guid SourceDumpId { get; }
    public AtomKind Kind { get; }
    public string Title { get; private set; }
    public string NormalizedContent { get; private set; }
    public IReadOnlyList<string> Tags => _tags;
    public CognitiveMetadata Metadata { get; private set; }
    public AtomLifecycleState LifecycleState { get; private set; }
    public int DeferCount { get; private set; }
    public SpacedRepetitionState? SpacedRepetition { get; private set; }
    public VaultLocation? VaultLocation { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? DeferredUntil { get; private set; }

    public bool HasChronicAvoidanceSignal => DeferCount >= AvoidanceDeferThreshold;

    public static Result<ThoughtAtom> Create(
        Guid sourceDumpId,
        AtomKind kind,
        string title,
        string normalizedContent,
        CognitiveMetadata metadata,
        DateTimeOffset createdAt,
        IEnumerable<string>? tags = null,
        VaultLocation? vaultLocation = null,
        SpacedRepetitionState? spacedRepetition = null,
        Guid? id = null)
    {
        if (sourceDumpId == Guid.Empty)
        {
            return Result<ThoughtAtom>.Failure(
                Error.Validation("thought_atom.empty_source_dump", "SourceDumpId must not be empty."));
        }

        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(normalizedContent))
        {
            return Result<ThoughtAtom>.Failure(
                Error.Validation("thought_atom.empty_text", "ThoughtAtom requires non-empty title and normalized content."));
        }

        if (metadata is null)
        {
            return Result<ThoughtAtom>.Failure(
                Error.Validation("thought_atom.missing_metadata", "CognitiveMetadata is required and must be preserved."));
        }

        SpacedRepetitionState? effectiveSm2 = kind == AtomKind.Knowledge
            ? spacedRepetition ?? SpacedRepetitionState.CreateInitial(createdAt)
            : spacedRepetition;

        List<string> normalizedTags = NormalizeTags(tags);
        ThoughtAtomSnapshot snapshot = new(
            id ?? Guid.NewGuid(),
            sourceDumpId,
            kind,
            title.Trim(),
            normalizedContent.Trim(),
            normalizedTags,
            metadata,
            AtomLifecycleState.Active,
            0,
            effectiveSm2,
            vaultLocation,
            createdAt,
            createdAt,
            null,
            null);

        return Result<ThoughtAtom>.Success(new ThoughtAtom(snapshot, normalizedTags));
    }

    public static ThoughtAtom Rehydrate(ThoughtAtomSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new ThoughtAtom(snapshot, NormalizeTags(snapshot.Tags));
    }

    public Result Complete(DateTimeOffset now)
    {
        if (LifecycleState == AtomLifecycleState.Archived)
        {
            return Result.Failure(
                Error.Conflict("thought_atom.archived", "An archived atom cannot be marked completed."));
        }

        LifecycleState = AtomLifecycleState.Completed;
        CompletedAt = now;
        DeferredUntil = null;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result Defer(DateTimeOffset now, DateTimeOffset? deferredUntil = null)
    {
        if (LifecycleState is AtomLifecycleState.Completed or AtomLifecycleState.Archived)
        {
            return Result.Failure(
                Error.Conflict("thought_atom.cannot_defer", "Completed or archived atoms cannot be deferred."));
        }

        LifecycleState = AtomLifecycleState.Deferred;
        DeferCount++;
        DeferredUntil = deferredUntil;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result Archive(DateTimeOffset now)
    {
        LifecycleState = AtomLifecycleState.Archived;
        DeferredUntil = null;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result Reactivate(DateTimeOffset now)
    {
        LifecycleState = AtomLifecycleState.Active;
        DeferredUntil = null;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result<SpacedRepetitionState> ApplyReview(int quality, DateTimeOffset now)
    {
        if (Kind != AtomKind.Knowledge && SpacedRepetition is null)
        {
            return Result<SpacedRepetitionState>.Failure(
                Error.Validation("thought_atom.not_reviewable", "Only knowledge atoms with spaced repetition state support SM-2 reviews."));
        }

        SpacedRepetitionState current = SpacedRepetition ?? SpacedRepetitionState.CreateInitial(CreatedAt);
        Result<SpacedRepetitionState> nextResult = current.ApplyReview(quality, now);
        if (nextResult.IsFailure)
        {
            return nextResult;
        }

        SpacedRepetition = nextResult.Value;
        UpdatedAt = now;
        return nextResult;
    }

    public Result UpdateEnrichment(
        string title,
        string normalizedContent,
        CognitiveMetadata metadata,
        DateTimeOffset now,
        IEnumerable<string>? tags = null)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(normalizedContent))
        {
            return Result.Failure(
                Error.Validation("thought_atom.invalid_enrichment", "Title and normalized content cannot be empty."));
        }

        if (metadata is null)
        {
            return Result.Failure(
                Error.Validation("thought_atom.missing_metadata", "CognitiveMetadata must be preserved during enrichment."));
        }

        Title = title.Trim();
        NormalizedContent = normalizedContent.Trim();
        Metadata = metadata;

        if (tags is not null)
        {
            _tags.Clear();
            _tags.AddRange(NormalizeTags(tags));
        }

        UpdatedAt = now;
        return Result.Success();
    }

    public void UpdateVaultLocation(VaultLocation vaultLocation, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(vaultLocation);
        VaultLocation = vaultLocation;
        UpdatedAt = now;
    }

    private static List<string> NormalizeTags(IEnumerable<string>? tags)
    {
        if (tags is null)
        {
            return [];
        }

        return tags
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Select(tag => tag.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
