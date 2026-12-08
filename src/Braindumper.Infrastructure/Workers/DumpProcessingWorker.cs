using Braindumper.Application.Abstractions;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Braindumper.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Braindumper.Infrastructure.Workers;

public sealed class DumpProcessingWorker : BackgroundService
{
    public const int DefaultMaxRetryAttempts = 3;
    private const int RecoveryBatchSize = 100;

    private readonly IDumpProcessingSignal _signal;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SqliteSchemaInitializer _schemaInitializer;
    private readonly ILogger<DumpProcessingWorker> _logger;
    private readonly int _maxRetryAttempts;
    private readonly TimeSpan _baseRetryDelay;

    public DumpProcessingWorker(
        IDumpProcessingSignal signal,
        IServiceScopeFactory scopeFactory,
        SqliteSchemaInitializer schemaInitializer,
        ILogger<DumpProcessingWorker>? logger = null,
        int maxRetryAttempts = DefaultMaxRetryAttempts,
        TimeSpan? baseRetryDelay = null)
    {
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(schemaInitializer);

        _signal = signal;
        _scopeFactory = scopeFactory;
        _schemaInitializer = schemaInitializer;
        _logger = logger ?? NullLogger<DumpProcessingWorker>.Instance;
        _maxRetryAttempts = Math.Clamp(maxRetryAttempts, 1, 10);
        _baseRetryDelay = baseRetryDelay ?? TimeSpan.FromSeconds(2);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _schemaInitializer.InitializeAsync(stoppingToken);
        await RecoverPendingDumpsAsync(stoppingToken);

        await foreach (Guid dumpId in _signal.WaitForDumpsAsync(stoppingToken))
        {
            await ProcessDumpSafelyAsync(dumpId, stoppingToken);
        }
    }

    public async Task<int> RecoverPendingDumpsAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IThoughtDumpRepository dumpRepository = scope.ServiceProvider.GetRequiredService<IThoughtDumpRepository>();

        IReadOnlyList<ThoughtDump> pending = await dumpRepository.GetPendingForRecoveryAsync(
            RecoveryBatchSize,
            cancellationToken);

        foreach (ThoughtDump dump in pending)
        {
            await _signal.NotifyDumpQueuedAsync(dump.Id, cancellationToken);
        }

        if (pending.Count > 0)
        {
            WorkersLog.CrashRecoveryCompleted(_logger, pending.Count);
        }

        return pending.Count;
    }

    public async Task ProcessDumpSafelyAsync(Guid dumpId, CancellationToken stoppingToken)
    {
        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            ICognitivePipeline pipeline = scope.ServiceProvider.GetRequiredService<ICognitivePipeline>();
            IThoughtDumpRepository dumpRepository = scope.ServiceProvider.GetRequiredService<IThoughtDumpRepository>();

            Result<PipelineRunResult> result = await pipeline.ProcessDumpAsync(dumpId, stoppingToken);
            if (result.IsFailure)
            {
                await HandlePipelineFailureAsync(dumpRepository, dumpId, result.Error, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            WorkersLog.DumpUnhandledError(_logger, dumpId, ex);
        }
    }

    private async Task HandlePipelineFailureAsync(
        IThoughtDumpRepository dumpRepository,
        Guid dumpId,
        Error error,
        CancellationToken stoppingToken)
    {
        if (!IsRetryableError(error))
        {
            return;
        }

        ThoughtDump? dump = await dumpRepository.GetByIdAsync(dumpId, stoppingToken);
        if (dump is null || dump.Status != DumpStatus.Failed)
        {
            return;
        }

        if (dump.RetryCount >= _maxRetryAttempts)
        {
            WorkersLog.DumpRetriesExhausted(_logger, dumpId, dump.RetryCount, _maxRetryAttempts, error.Code, error.Message);
            return;
        }

        Result requeueResult = dump.RequeueForRetry();
        if (requeueResult.IsFailure)
        {
            return;
        }

        await dumpRepository.UpdateAsync(dump, stoppingToken);

        double multiplier = Math.Pow(2, Math.Max(0, dump.RetryCount - 1));
        TimeSpan delay = TimeSpan.FromMilliseconds(_baseRetryDelay.TotalMilliseconds * multiplier);
        WorkersLog.DumpRetryScheduled(_logger, dumpId, error.Code, dump.RetryCount, _maxRetryAttempts, delay.TotalSeconds);

        _ = ScheduleDelayedRequeueAsync(dumpId, delay, stoppingToken);
    }

    private async Task ScheduleDelayedRequeueAsync(Guid dumpId, TimeSpan delay, CancellationToken stoppingToken)
    {
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, stoppingToken);
            }

            await _signal.NotifyDumpQueuedAsync(dumpId, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Worker shutdown cancels pending retry timers cleanly.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            WorkersLog.RetryScheduleFailed(_logger, dumpId, ex);
        }
    }

    private static bool IsRetryableError(Error error) =>
        error.Type is ErrorType.ExternalFailure or ErrorType.Unexpected;
}
