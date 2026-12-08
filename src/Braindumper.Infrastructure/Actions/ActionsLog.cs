using Microsoft.Extensions.Logging;

namespace Braindumper.Infrastructure.Actions;

internal static partial class ActionsLog
{
    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Warning,
        Message = "Web Push is enabled but VAPID public/private key configuration is incomplete.")]
    public static partial void WebPushVapidIncomplete(ILogger logger);

    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Warning,
        Message = "Skipping push subscription {SubscriptionId} with non-HTTPS endpoint.")]
    public static partial void WebPushNonHttpsEndpoint(ILogger logger, Guid subscriptionId);

    [LoggerMessage(
        EventId = 2003,
        Level = LogLevel.Warning,
        Message = "Web Push delivery failed for subscription {SubscriptionId} with HTTP {StatusCode}.")]
    public static partial void WebPushHttpFailure(ILogger logger, Guid subscriptionId, int statusCode);

    [LoggerMessage(
        EventId = 2004,
        Level = LogLevel.Warning,
        Message = "Web Push network failure for subscription {SubscriptionId}.")]
    public static partial void WebPushNetworkFailure(ILogger logger, Guid subscriptionId, Exception exception);

    [LoggerMessage(
        EventId = 2005,
        Level = LogLevel.Information,
        Message = "notify-send binary not found; falling back cleanly in headless environment.")]
    public static partial void NotifySendMissing(ILogger logger);

    [LoggerMessage(
        EventId = 2006,
        Level = LogLevel.Warning,
        Message = "notify-send timed out; falling back cleanly.")]
    public static partial void NotifySendTimeout(ILogger logger);

    [LoggerMessage(
        EventId = 2007,
        Level = LogLevel.Warning,
        Message = "notify-send exited with status {ExitCode} ({Stderr}); falling back cleanly.")]
    public static partial void NotifySendNonZeroExit(ILogger logger, int? exitCode, string stderr);

    [LoggerMessage(
        EventId = 2008,
        Level = LogLevel.Warning,
        Message = "CalDAV PUT failed for {ResourceUri}.")]
    public static partial void CalDavNetworkError(ILogger logger, Uri resourceUri, Exception exception);

    [LoggerMessage(
        EventId = 2009,
        Level = LogLevel.Warning,
        Message = "Webhook '{WebhookName}' network request failed.")]
    public static partial void WebhookNetworkError(ILogger logger, string webhookName, Exception exception);

    [LoggerMessage(
        EventId = 2010,
        Level = LogLevel.Warning,
        Message = "Local script '{ScriptName}' timed out after {TimeoutSeconds}s.")]
    public static partial void LocalScriptTimedOut(ILogger logger, string scriptName, int timeoutSeconds);
}
