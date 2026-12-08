using Braindumper.Domain.Common;

namespace Braindumper.Domain.Thoughts;

public sealed record AtomLink
{
    private AtomLink(
        Guid id,
        Guid sourceAtomId,
        Guid targetAtomId,
        AtomLinkType linkType,
        double confidence,
        DateTimeOffset createdAt)
    {
        Id = id;
        SourceAtomId = sourceAtomId;
        TargetAtomId = targetAtomId;
        LinkType = linkType;
        Confidence = confidence;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public Guid SourceAtomId { get; }

    public Guid TargetAtomId { get; }

    public AtomLinkType LinkType { get; }

    public double Confidence { get; }

    public DateTimeOffset CreatedAt { get; }

    public static Result<AtomLink> Create(
        Guid sourceAtomId,
        Guid targetAtomId,
        AtomLinkType linkType,
        double confidence,
        DateTimeOffset createdAt,
        Guid? id = null)
    {
        if (sourceAtomId == Guid.Empty || targetAtomId == Guid.Empty)
        {
            return Result<AtomLink>.Failure(
                Error.Validation("atom_link.empty_id", "Source and target atom IDs must not be empty."));
        }

        if (sourceAtomId == targetAtomId)
        {
            return Result<AtomLink>.Failure(
                Error.Validation("atom_link.self_link", "An atom cannot link to itself."));
        }

        if (double.IsNaN(confidence) || double.IsInfinity(confidence) || confidence is < 0.0 or > 1.0)
        {
            return Result<AtomLink>.Failure(
                Error.Validation("atom_link.invalid_confidence", "Link confidence must be between 0.0 and 1.0."));
        }

        return Result<AtomLink>.Success(
            new AtomLink(id ?? Guid.NewGuid(), sourceAtomId, targetAtomId, linkType, confidence, createdAt));
    }
}
