using Braindumper.Application.Abstractions;
using Braindumper.Infrastructure.Realtime;

namespace Braindumper.Api.Realtime;

public sealed class SseRealtimeEventPublisher : IRealtimeEventPublisher
{
    private readonly InMemoryRealtimeEventPublisher _broker = new();

    public Task PublishAsync(RealtimeEvent realtimeEvent, CancellationToken cancellationToken = default) =>
        _broker.PublishAsync(realtimeEvent, cancellationToken);

    public IAsyncEnumerable<RealtimeEvent> SubscribeAsync(CancellationToken cancellationToken = default) =>
        _broker.SubscribeAsync(cancellationToken);
}
