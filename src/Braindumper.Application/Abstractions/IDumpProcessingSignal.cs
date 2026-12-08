namespace Braindumper.Application.Abstractions;

public interface IDumpProcessingSignal
{
    ValueTask NotifyDumpQueuedAsync(Guid dumpId, CancellationToken cancellationToken = default);

    IAsyncEnumerable<Guid> WaitForDumpsAsync(CancellationToken cancellationToken = default);
}
