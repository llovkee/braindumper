namespace Braindumper.Infrastructure.Actions;

public sealed record WebPushNotification(
    string Title,
    string Body,
    string Urgency = "normal",
    string? Tag = null);

public sealed record WebPushDispatchSummary(
    bool Enabled,
    int AttemptedCount,
    int DeliveredCount,
    int FailedCount,
    string? Note = null);

public interface IWebPushDispatcher
{
    Task<WebPushDispatchSummary> DispatchAsync(
        WebPushNotification notification,
        CancellationToken cancellationToken = default);
}
