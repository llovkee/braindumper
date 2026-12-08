using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Braindumper.Infrastructure.Actions;

public sealed class OsNotificationPlugin : IActionPlugin
{
    private const int MaxTitleLength = 200;
    private const int MaxBodyLength = 1000;
    private static readonly TimeSpan NotifyTimeout = TimeSpan.FromSeconds(5);
    private static readonly HashSet<string> AllowedUrgencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "low",
        "normal",
        "critical"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ActionPluginsOptions _options;
    private readonly IWebPushDispatcher _webPushDispatcher;
    private readonly IProcessRunner _processRunner;
    private readonly ILogger<OsNotificationPlugin> _logger;

    public OsNotificationPlugin(
        IOptions<ActionPluginsOptions> options,
        IWebPushDispatcher webPushDispatcher,
        ILogger<OsNotificationPlugin> logger,
        IProcessRunner? processRunner = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(webPushDispatcher);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options.Value;
        _webPushDispatcher = webPushDispatcher;
        _logger = logger;
        _processRunner = processRunner ?? new SafeProcessRunner();
    }

    public ActionType ActionType => ActionType.SendNotification;

    public AutonomyLevel DefaultAutonomy => AutonomyLevel.RequireApproval;

    public Task<ActionValidationResult> ValidateAsync(ActionProposal proposal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        Result<NotificationPayload> parsed = ParseAndValidatePayload(proposal);
        ActionValidationResult result = parsed.IsSuccess
            ? ActionValidationResult.Valid()
            : ActionValidationResult.Invalid(parsed.Error.Message);

        return Task.FromResult(result);
    }

    public async Task<Result<ActionExecutionResult>> ExecuteAsync(
        ActionProposal proposal,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        Result<NotificationPayload> parsed = ParseAndValidatePayload(proposal);
        if (parsed.IsFailure)
        {
            return Result<ActionExecutionResult>.Failure(parsed.Error);
        }

        NotificationPayload payload = parsed.Value;
        string normalizedUrgency = string.IsNullOrWhiteSpace(payload.Urgency)
            ? "normal"
            : payload.Urgency.Trim().ToLowerInvariant();

        string osStatus = await DispatchLinuxNotificationAsync(payload.Title.Trim(), payload.Body.Trim(), normalizedUrgency, cancellationToken);

        WebPushDispatchSummary webPushSummary = await _webPushDispatcher.DispatchAsync(
            new WebPushNotification(payload.Title.Trim(), payload.Body.Trim(), normalizedUrgency, payload.Tag?.Trim()),
            cancellationToken);

        string outputJson = JsonSerializer.Serialize(new
        {
            osNotificationStatus = osStatus,
            webPush = webPushSummary
        });

        string summary = $"Wysłano powiadomienie (OS: {osStatus}, WebPush: {webPushSummary.DeliveredCount}/{webPushSummary.AttemptedCount}).";
        return Result<ActionExecutionResult>.Success(new ActionExecutionResult(true, summary, outputJson));
    }

    private async Task<string> DispatchLinuxNotificationAsync(
        string title,
        string body,
        string urgency,
        CancellationToken cancellationToken)
    {
        if (!_options.EnableOsNotifications)
        {
            return "disabled";
        }

        ProcessRunRequest request = new(
            FileName: "notify-send",
            Arguments: ["--app-name", "Braindumper", "--urgency", urgency, "--", title, body],
            Timeout: NotifyTimeout);

        ProcessRunResult runResult = await _processRunner.RunAsync(request, cancellationToken);
        if (runResult.ExecutableNotFound)
        {
            ActionsLog.NotifySendMissing(_logger);
            return "fallback_headless_no_binary";
        }

        if (runResult.TimedOut)
        {
            ActionsLog.NotifySendTimeout(_logger);
            return "fallback_timeout";
        }

        if (!runResult.Started || runResult.ExitCode != 0)
        {
            ActionsLog.NotifySendNonZeroExit(_logger, runResult.ExitCode, runResult.StandardError);
            return "fallback_headless_unavailable";
        }

        return "delivered";
    }

    private static Result<NotificationPayload> ParseAndValidatePayload(ActionProposal proposal)
    {
        if (proposal.ActionType != ActionType.SendNotification)
        {
            return Result<NotificationPayload>.Failure(
                Error.Validation("notification.wrong_action_type", $"Oczekiwano SendNotification, otrzymano {proposal.ActionType}."));
        }

        NotificationPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<NotificationPayload>(proposal.PayloadJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            return Result<NotificationPayload>.Failure(
                Error.Validation("notification.invalid_json", $"Nieprawidłowy JSON ładunku powiadomienia: {ex.Message}"));
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.Title) || string.IsNullOrWhiteSpace(payload.Body))
        {
            return Result<NotificationPayload>.Failure(
                Error.Validation("notification.missing_fields", "Powiadomienie wymaga niepustego tytułu i treści."));
        }

        if (payload.Title.Trim().Length > MaxTitleLength || payload.Body.Trim().Length > MaxBodyLength)
        {
            return Result<NotificationPayload>.Failure(
                Error.Validation("notification.too_long", "Tytuł lub treść powiadomienia przekracza dozwoloną długość."));
        }

        if (!string.IsNullOrWhiteSpace(payload.Urgency) && !AllowedUrgencies.Contains(payload.Urgency.Trim()))
        {
            return Result<NotificationPayload>.Failure(
                Error.Validation("notification.invalid_urgency", "Priorytet powiadomienia musi mieć wartość low, normal lub critical."));
        }

        return Result<NotificationPayload>.Success(payload);
    }

    private sealed record NotificationPayload(
        string Title,
        string Body,
        string? Urgency = null,
        string? Tag = null);
}
