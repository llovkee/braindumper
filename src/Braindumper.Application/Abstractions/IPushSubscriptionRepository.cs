using Braindumper.Domain.Common;

namespace Braindumper.Application.Abstractions;

public sealed record PushSubscriptionRecord(
    Guid Id,
    string Endpoint,
    string P256dh,
    string Auth,
    string? UserAgent,
    DateTimeOffset CreatedAt);

public interface IPushSubscriptionRepository
{
    Task<Result<PushSubscriptionRecord>> UpsertAsync(
        PushSubscriptionRecord subscription,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PushSubscriptionRecord>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<Result> DeleteByEndpointAsync(string endpoint, CancellationToken cancellationToken = default);
}
