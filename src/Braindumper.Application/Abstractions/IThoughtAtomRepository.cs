using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Abstractions;

public interface IThoughtAtomRepository
{
    Task<Result> UpsertAsync(ThoughtAtom atom, CancellationToken cancellationToken = default);

    Task<ThoughtAtom?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ThoughtAtom>> GetByDumpIdAsync(Guid dumpId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ThoughtAtom>> GetActiveAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ThoughtAtom>> GetByLifecycleStatesAsync(
        IReadOnlyCollection<AtomLifecycleState> states,
        int limit = 200,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ThoughtAtom>> GetDueForReviewAsync(
        DateTimeOffset asOf,
        int limit = 20,
        CancellationToken cancellationToken = default);

    Task<Result> AddLinksAsync(IReadOnlyList<AtomLink> links, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AtomLink>> GetLinksForAtomAsync(Guid atomId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AtomLink>> GetAllLinksAsync(int limit = 500, CancellationToken cancellationToken = default);

    Task<Result> UpsertEmbeddingAsync(
        Guid atomId,
        float[] embedding,
        string modelName,
        CancellationToken cancellationToken = default);
}
