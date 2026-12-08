using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Application.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Braindumper.Infrastructure.Workers;

public sealed class SurfacingSchedulerWorker : BackgroundService
{
    private static readonly TimeSpan MinimumRepublishCooldown = TimeSpan.FromMinutes(60);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IClock _clock;
    private readonly SurfacingOptions _options;
    private readonly ILogger<SurfacingSchedulerWorker> _logger;

    private string? _lastPublishedFingerprint;
    private DateTimeOffset _lastPublishedAt = DateTimeOffset.MinValue;

    public SurfacingSchedulerWorker(
        IServiceScopeFactory scopeFactory,
        IClock clock,
        IOptions<SurfacingOptions> options,
        ILogger<SurfacingSchedulerWorker>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(options);

        _scopeFactory = scopeFactory;
        _clock = clock;
        _options = options.Value;
        _logger = logger ?? NullLogger<SurfacingSchedulerWorker>.Instance;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TimeSpan interval = TimeSpan.FromMinutes(Math.Clamp(_options.SchedulerIntervalMinutes, 1, 1440));
        using PeriodicTimer timer = new(interval);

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
            ISurfacingEngine surfacingEngine = scope.ServiceProvider.GetRequiredService<ISurfacingEngine>();
            IRealtimeEventPublisher eventPublisher = scope.ServiceProvider.GetRequiredService<IRealtimeEventPublisher>();

            SurfacingPlan plan = await surfacingEngine.BuildSurfacePlanAsync(cancellationToken: stoppingToken);
            if (plan.FocusItems.Count == 0 && plan.DueReviews.Count == 0)
            {
                return false;
            }

            string fingerprint = BuildPlanFingerprint(plan);
            DateTimeOffset now = _clock.UtcNow;

            if (!ShouldPublish(fingerprint, now))
            {
                return false;
            }

            await eventPublisher.PublishAsync(
                new RealtimeEvent(
                    SseEventTypes.SurfaceRefreshed,
                    now,
                    new
                    {
                        effectiveEnergy = plan.EffectiveEnergy.ToString(),
                        focusMode = plan.FocusMode.ToString(),
                        focusItemCount = plan.FocusItems.Count,
                        dueReviewCount = plan.DueReviews.Count
                    }),
                stoppingToken);

            _lastPublishedFingerprint = fingerprint;
            _lastPublishedAt = now;
            return true;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            WorkersLog.SurfacingIterationFailed(_logger, ex);
            return false;
        }
    }

    private bool ShouldPublish(string fingerprint, DateTimeOffset now)
    {
        if (!string.Equals(_lastPublishedFingerprint, fingerprint, StringComparison.Ordinal))
        {
            return true;
        }

        return (now - _lastPublishedAt) >= MinimumRepublishCooldown;
    }

    private static string BuildPlanFingerprint(SurfacingPlan plan)
    {
        string focusIds = string.Join(',', plan.FocusItems.Select(i => i.Atom.Id.ToString("N")));
        string reviewIds = string.Join(',', plan.DueReviews.Select(r => r.Id.ToString("N")));
        return $"{plan.EffectiveEnergy}|{plan.FocusMode}|{focusIds}|{reviewIds}";
    }
}
