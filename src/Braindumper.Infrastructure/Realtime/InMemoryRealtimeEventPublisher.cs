using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Braindumper.Application.Abstractions;

namespace Braindumper.Infrastructure.Realtime;

public sealed class InMemoryRealtimeEventPublisher : IRealtimeEventPublisher
{
    private const int SubscriberChannelCapacity = 256;

    private readonly ConcurrentDictionary<Guid, Channel<RealtimeEvent>> _subscribers = new();

    public Task PublishAsync(RealtimeEvent realtimeEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(realtimeEvent);
        cancellationToken.ThrowIfCancellationRequested();

        foreach (Channel<RealtimeEvent> channel in _subscribers.Values)
        {
            channel.Writer.TryWrite(realtimeEvent);
        }

        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<RealtimeEvent> SubscribeAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Guid subscriberId = Guid.NewGuid();
        Channel<RealtimeEvent> channel = Channel.CreateBounded<RealtimeEvent>(new BoundedChannelOptions(SubscriberChannelCapacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.DropOldest
        });

        _subscribers[subscriberId] = channel;
        try
        {
            await foreach (RealtimeEvent item in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return item;
            }
        }
        finally
        {
            _subscribers.TryRemove(subscriberId, out _);
            channel.Writer.TryComplete();
        }
    }
}
