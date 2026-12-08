using System.Net;
using System.Text;
using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Braindumper.Infrastructure.Actions;

public sealed class WebPushDispatcher : IWebPushDispatcher
{
    public const string HttpClientName = "Braindumper.WebPush";
    private static readonly TimeSpan DispatchTimeout = TimeSpan.FromSeconds(10);

    private readonly IPushSubscriptionRepository _subscriptionRepository;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly WebPushOptions _options;
    private readonly ILogger<WebPushDispatcher> _logger;

    public WebPushDispatcher(
        IPushSubscriptionRepository subscriptionRepository,
        IHttpClientFactory httpClientFactory,
        IOptions<ActionPluginsOptions> options,
        ILogger<WebPushDispatcher> logger)
    {
        ArgumentNullException.ThrowIfNull(subscriptionRepository);
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _subscriptionRepository = subscriptionRepository;
        _httpClientFactory = httpClientFactory;
        _options = options.Value.WebPush;
        _logger = logger;
    }

    public async Task<WebPushDispatchSummary> DispatchAsync(
        WebPushNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (!_options.Enabled)
        {
            return new WebPushDispatchSummary(false, 0, 0, 0, "Web Push is disabled.");
        }

        if (!HasValidVapidConfiguration())
        {
            ActionsLog.WebPushVapidIncomplete(_logger);
            return new WebPushDispatchSummary(true, 0, 0, 0, "Web Push VAPID configuration incomplete.");
        }

        IReadOnlyList<PushSubscriptionRecord> subscriptions = await _subscriptionRepository.GetAllAsync(cancellationToken);
        if (subscriptions.Count == 0)
        {
            return new WebPushDispatchSummary(true, 0, 0, 0, "No active push subscriptions.");
        }

        string payloadJson = JsonSerializer.Serialize(new
        {
            title = notification.Title,
            body = notification.Body,
            urgency = notification.Urgency,
            tag = notification.Tag
        });

        int delivered = 0;
        int failed = 0;
        HttpClient httpClient = _httpClientFactory.CreateClient(HttpClientName);

        foreach (PushSubscriptionRecord subscription in subscriptions)
        {
            bool sent = await SendSingleAsync(httpClient, subscription, payloadJson, cancellationToken);
            if (sent)
            {
                delivered++;
            }
            else
            {
                failed++;
            }
        }

        return new WebPushDispatchSummary(true, subscriptions.Count, delivered, failed);
    }

    private bool HasValidVapidConfiguration()
    {
        if (string.IsNullOrWhiteSpace(_options.VapidPublicKey) || string.IsNullOrWhiteSpace(_options.VapidPrivateKeyEnv))
        {
            return false;
        }

        string? privateKey = Environment.GetEnvironmentVariable(_options.VapidPrivateKeyEnv);
        return !string.IsNullOrWhiteSpace(privateKey);
    }

    private async Task<bool> SendSingleAsync(
        HttpClient httpClient,
        PushSubscriptionRecord subscription,
        string payloadJson,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(subscription.Endpoint, UriKind.Absolute, out Uri? endpointUri)
            || endpointUri.Scheme != Uri.UriSchemeHttps)
        {
            ActionsLog.WebPushNonHttpsEndpoint(_logger, subscription.Id);
            return false;
        }

        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(DispatchTimeout);

        using HttpRequestMessage request = new(HttpMethod.Post, endpointUri)
        {
            Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("TTL", "3600");
        request.Headers.TryAddWithoutValidation("Urgency", "normal");

        try
        {
            using HttpResponseMessage response = await httpClient.SendAsync(request, timeoutCts.Token);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            if (response.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
            {
                await _subscriptionRepository.DeleteByEndpointAsync(subscription.Endpoint, cancellationToken);
            }

            ActionsLog.WebPushHttpFailure(_logger, subscription.Id, (int)response.StatusCode);
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            ActionsLog.WebPushNetworkFailure(_logger, subscription.Id, ex);
            return false;
        }
    }
}
