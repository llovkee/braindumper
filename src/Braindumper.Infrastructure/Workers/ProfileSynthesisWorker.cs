using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Braindumper.Infrastructure.Workers;

public sealed class ProfileSynthesisWorker : BackgroundService
{
    private static readonly TimeSpan PeriodicFallbackInterval = TimeSpan.FromHours(6);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IClock _clock;
    private readonly SurfacingOptions _options;
    private readonly ILogger<ProfileSynthesisWorker> _logger;

    private DateTimeOffset _lastSynthesizedAt;

    public ProfileSynthesisWorker(
        IServiceScopeFactory scopeFactory,
        IClock clock,
        IOptions<SurfacingOptions> options,
        ILogger<ProfileSynthesisWorker>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(options);

        _scopeFactory = scopeFactory;
        _clock = clock;
        _options = options.Value;
        _logger = logger ?? NullLogger<ProfileSynthesisWorker>.Instance;
        _lastSynthesizedAt = clock.UtcNow;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TimeSpan checkInterval = TimeSpan.FromMinutes(Math.Clamp(_options.SchedulerIntervalMinutes, 1, 60));
        using PeriodicTimer timer = new(checkInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunIterationAsync(stoppingToken);
        }
    }

    public async Task<bool> RunIterationAsync(CancellationToken stoppingToken)
    {
        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            IThoughtDumpRepository dumpRepository = scope.ServiceProvider.GetRequiredService<IThoughtDumpRepository>();

            DateTimeOffset now = _clock.UtcNow;
            int processedSince = await dumpRepository.CountProcessedSinceAsync(_lastSynthesizedAt, stoppingToken);
            int dumpThreshold = Math.Max(1, _options.ProfileSynthesisDumpInterval);

            bool shouldRun = processedSince >= dumpThreshold
                || (now - _lastSynthesizedAt) >= PeriodicFallbackInterval;

            if (!shouldRun)
            {
                return false;
            }

            IProfileSynthesisService synthesisService = scope.ServiceProvider.GetRequiredService<IProfileSynthesisService>();
            Result<ProfileSynthesisReport> result = await synthesisService.SynthesizeAsync(stoppingToken);

            if (result.IsFailure)
            {
                WorkersLog.ProfileSynthesisFailed(_logger, result.Error.Message);
                return false;
            }

            _lastSynthesizedAt = now;
            WorkersLog.ProfileSynthesisCompleted(_logger, result.Value.EventsAnalyzed, result.Value.TraitsUpdated);
            return true;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            WorkersLog.ProfileSynthesisFailed(_logger, ex.Message, ex);
            return false;
        }
    }
}
