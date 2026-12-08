using System.Collections.Concurrent;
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

    public IAsyncEnumerable<RealtimeEvent> SubscribeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Guid subscriberId = Guid.NewGuid();
        Channel<RealtimeEvent> channel = Channel.CreateBounded<RealtimeEvent>(
            new BoundedChannelOptions(SubscriberChannelCapacity)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest
            });

        _subscribers[subscriberId] = channel;
        return new EventSubscription(_subscribers, subscriberId, channel, cancellationToken);
    }

    private sealed class EventSubscription : IAsyncEnumerable<RealtimeEvent>, IAsyncEnumerator<RealtimeEvent>
    {
        private readonly ConcurrentDictionary<Guid, Channel<RealtimeEvent>> _subscribers;
        private readonly Guid _subscriberId;
        private readonly Channel<RealtimeEvent> _channel;
        private readonly CancellationToken _subscriptionToken;
        private IAsyncEnumerator<RealtimeEvent>? _innerEnumerator;
        private CancellationTokenSource? _linkedCts;
        private int _disposed;

        public EventSubscription(
            ConcurrentDictionary<Guid, Channel<RealtimeEvent>> subscribers,
            Guid subscriberId,
            Channel<RealtimeEvent> channel,
            CancellationToken subscriptionToken)
        {
            _subscribers = subscribers;
            _subscriberId = subscriberId;
            _channel = channel;
            _subscriptionToken = subscriptionToken;
        }

        public RealtimeEvent Current => _innerEnumerator is not null
            ? _innerEnumerator.Current
            : throw new InvalidOperationException("Enumerator subskrypcji zdarzeń nie został jeszcze uruchomiony.");

        public IAsyncEnumerator<RealtimeEvent> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            if (_innerEnumerator is not null)
            {
                throw new InvalidOperationException("Subskrypcja zdarzeń może być iterowana tylko raz.");
            }

            CancellationToken effectiveToken = ResolveToken(cancellationToken);
            _innerEnumerator = _channel.Reader.ReadAllAsync(effectiveToken).GetAsyncEnumerator(effectiveToken);
            return this;
        }

        public ValueTask<bool> MoveNextAsync() =>
            _innerEnumerator is not null
                ? _innerEnumerator.MoveNextAsync()
                : ValueTask.FromResult(false);

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _subscribers.TryRemove(_subscriberId, out _);
            _channel.Writer.TryComplete();

            if (_innerEnumerator is not null)
            {
                await _innerEnumerator.DisposeAsync().ConfigureAwait(false);
            }

            _linkedCts?.Dispose();
        }

        private CancellationToken ResolveToken(CancellationToken enumeratorToken)
        {
            if (!enumeratorToken.CanBeCanceled || enumeratorToken == _subscriptionToken)
            {
                return _subscriptionToken;
            }

            if (!_subscriptionToken.CanBeCanceled)
            {
                return enumeratorToken;
            }

            _linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_subscriptionToken, enumeratorToken);
            return _linkedCts.Token;
        }
    }
}
