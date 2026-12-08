using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Abstractions;

public interface IThoughtDumpRepository
{
    Task<Result<ThoughtDump>> AddAsync(ThoughtDump dump, CancellationToken cancellationToken = default);

    Task<ThoughtDump?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ThoughtDump?> GetByClientGeneratedIdAsync(string clientGeneratedId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ThoughtDump>> GetPendingForRecoveryAsync(int limit = 100, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ThoughtDump>> GetRecentAsync(int limit = 50, CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(ThoughtDump dump, CancellationToken cancellationToken = default);

    Task<int> CountProcessedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default);
}
