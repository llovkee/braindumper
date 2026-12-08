using Microsoft.Extensions.Logging;

namespace Braindumper.Infrastructure.Workers;

internal static partial class WorkersLog
{
    [LoggerMessage(
        EventId = 4001,
        Level = LogLevel.Information,
        Message = "Crash recovery re-enqueued {RecoveredCount} pending thought dump(s) from SQLite WAL.")]
    public static partial void CrashRecoveryCompleted(ILogger logger, int recoveredCount);

    [LoggerMessage(
        EventId = 4002,
        Level = LogLevel.Warning,
        Message = "Thought dump {DumpId} failed ({ErrorCode}); scheduling retry {Attempt}/{MaxAttempts} in {DelaySeconds}s.")]
    public static partial void DumpRetryScheduled(
        ILogger logger,
        Guid dumpId,
        string errorCode,
        int attempt,
        int maxAttempts,
        double delaySeconds);

    [LoggerMessage(
        EventId = 4003,
        Level = LogLevel.Error,
        Message = "Thought dump {DumpId} exhausted retries ({RetryCount}/{MaxAttempts}) with error {ErrorCode}: {ErrorMessage}.")]
    public static partial void DumpRetriesExhausted(
        ILogger logger,
        Guid dumpId,
        int retryCount,
        int maxAttempts,
        string errorCode,
        string errorMessage);

    [LoggerMessage(
        EventId = 4004,
        Level = LogLevel.Error,
        Message = "Unhandled exception while processing thought dump {DumpId}.")]
    public static partial void DumpUnhandledError(ILogger logger, Guid dumpId, Exception exception);

    [LoggerMessage(
        EventId = 4005,
        Level = LogLevel.Warning,
        Message = "Failed to schedule retry for thought dump {DumpId}.")]
    public static partial void RetryScheduleFailed(ILogger logger, Guid dumpId, Exception exception);

    [LoggerMessage(
        EventId = 4006,
        Level = LogLevel.Warning,
        Message = "Surfacing scheduler iteration failed.")]
    public static partial void SurfacingIterationFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        EventId = 4007,
        Level = LogLevel.Information,
        Message = "Profile synthesis completed: analyzed {EventsAnalyzed} events, updated {TraitsUpdated} traits.")]
    public static partial void ProfileSynthesisCompleted(ILogger logger, int eventsAnalyzed, int traitsUpdated);

    [LoggerMessage(
        EventId = 4008,
        Level = LogLevel.Warning,
        Message = "Profile synthesis iteration failed: {ErrorMessage}.")]
    public static partial void ProfileSynthesisFailed(ILogger logger, string errorMessage, Exception? exception = null);
}
