using System.Threading.Channels;
using Braindumper.Application.Abstractions;

namespace Braindumper.Infrastructure.Workers;

public sealed class DumpProcessingSignal : IDumpProcessingSignal
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false,
        AllowSynchronousContinuations = false
    });

    public ValueTask NotifyDumpQueuedAsync(Guid dumpId, CancellationToken cancellationToken = default)
    {
        if (dumpId == Guid.Empty)
        {
            return ValueTask.CompletedTask;
        }

        return _channel.Writer.WriteAsync(dumpId, cancellationToken);
    }

    public IAsyncEnumerable<Guid> WaitForDumpsAsync(CancellationToken cancellationToken = default) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}
