using System.Text.Json;
using System.Text.Json.Serialization;
using Braindumper.Api.Infrastructure;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Application.Options;
using Braindumper.Domain.Common;
using Microsoft.Extensions.Options;

namespace Braindumper.Api.Endpoints;

internal static class EventsEndpoints
{
    private static readonly JsonSerializerOptions SseJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static IEndpointRouteBuilder MapEventsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/events", StreamEventsAsync);
        endpoints.MapPost("/api/push/subscribe", SubscribePushAsync);
        endpoints.MapGet("/api/health", GetHealthAsync);
        endpoints.MapGet("/health", GetHealthAsync);

        return endpoints;
    }

    private static async Task StreamEventsAsync(
        HttpContext httpContext,
        IRealtimeEventPublisher eventPublisher,
        CancellationToken cancellationToken)
    {
        HttpResponse response = httpContext.Response;
        response.Headers.ContentType = "text/event-stream; charset=utf-8";
        response.Headers.CacheControl = "no-cache";
        response.Headers.Connection = "keep-alive";
        response.Headers["X-Accel-Buffering"] = "no";

        await using IAsyncEnumerator<RealtimeEvent> subscription = eventPublisher
            .SubscribeAsync(cancellationToken)
            .GetAsyncEnumerator(cancellationToken);

        try
        {
            await response.WriteAsync(": connected\n\n", cancellationToken);
            await response.Body.FlushAsync(cancellationToken);

            while (await subscription.MoveNextAsync())
            {
                RealtimeEvent realtimeEvent = subscription.Current;
                SseEventEnvelope envelope = new(realtimeEvent.EventType, realtimeEvent.OccurredAt, realtimeEvent.Payload);
                string serialized = JsonSerializer.Serialize(envelope, SseJsonOptions);
                await response.WriteAsync($"event: {realtimeEvent.EventType}\ndata: {serialized}\n\n", cancellationToken);
                await response.Body.FlushAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Client disconnected from the SSE stream cleanly.
        }
    }

    private static async Task<IResult> SubscribePushAsync(
        PushSubscriptionRequest request,
        IPushSubscriptionRepository subscriptionRepository,
        IClock clock,
        CancellationToken cancellationToken)
    {
        Error? validationError = ValidatePushRequest(request);
        if (validationError is not null)
        {
            return ApiResultMapper.ToProblem(validationError);
        }

        PushSubscriptionRecord record = new(
            Guid.NewGuid(),
            request.Endpoint.Trim(),
            request.Keys.P256dh.Trim(),
            request.Keys.Auth.Trim(),
            string.IsNullOrWhiteSpace(request.UserAgent) ? null : request.UserAgent.Trim(),
            clock.UtcNow);

        Result<PushSubscriptionRecord> saved = await subscriptionRepository.UpsertAsync(record, cancellationToken);
        return ApiResultMapper.ToResult(
            saved,
            sub => Results.Created(
                $"/api/push/subscribe/{sub.Id}",
                new PushSubscriptionResponse(sub.Id, sub.Endpoint, sub.CreatedAt)));
    }

    private static async Task<IResult> GetHealthAsync(
        IUserProfileRepository profileRepository,
        IOptions<AiOptions> aiOptions,
        IClock clock,
        CancellationToken cancellationToken)
    {
        _ = await profileRepository.GetCurrentStateAsync(cancellationToken);

        return Results.Ok(new HealthResponse(
            Status: "ok",
            Timestamp: clock.UtcNow,
            Database: "ok",
            DefaultAiProvider: aiOptions.Value.DefaultProvider));
    }

    private static Error? ValidatePushRequest(PushSubscriptionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Endpoint)
            || !Uri.TryCreate(request.Endpoint.Trim(), UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return Error.Validation("push_subscription.invalid_endpoint", "Wymagany poprawny adres HTTP(S) subskrypcji push.");
        }

        if (request.Keys is null
            || string.IsNullOrWhiteSpace(request.Keys.P256dh)
            || string.IsNullOrWhiteSpace(request.Keys.Auth))
        {
            return Error.Validation("push_subscription.missing_keys", "Wymagane klucze subskrypcji push (p256dh i auth).");
        }

        return null;
    }
}
