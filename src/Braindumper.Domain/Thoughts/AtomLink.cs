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
                Error.Validation("atom_link.empty_id", "Identyfikatory atomu źródłowego i docelowego nie mogą być puste."));
        }

        if (sourceAtomId == targetAtomId)
        {
            return Result<AtomLink>.Failure(
                Error.Validation("atom_link.self_link", "Atom nie może wskazywać sam na siebie."));
        }

        if (double.IsNaN(confidence) || double.IsInfinity(confidence) || confidence is < 0.0 or > 1.0)
        {
            return Result<AtomLink>.Failure(
                Error.Validation("atom_link.invalid_confidence", "Pewność powiązania musi mieścić się w zakresie 0.0-1.0."));
        }

        return Result<AtomLink>.Success(
            new AtomLink(id ?? Guid.NewGuid(), sourceAtomId, targetAtomId, linkType, confidence, createdAt));
    }
}
