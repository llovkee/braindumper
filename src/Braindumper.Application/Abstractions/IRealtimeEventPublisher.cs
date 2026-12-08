namespace Braindumper.Application.Abstractions;

public sealed record RealtimeEvent(
    string EventType,
    DateTimeOffset OccurredAt,
    object Payload);

public interface IRealtimeEventPublisher
{
    Task PublishAsync(RealtimeEvent realtimeEvent, CancellationToken cancellationToken = default);

    IAsyncEnumerable<RealtimeEvent> SubscribeAsync(CancellationToken cancellationToken = default);
}
