using System.Text;
using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Braindumper.Infrastructure.Actions;

public sealed class WebhookActionPlugin : IActionPlugin
{
    public const string HttpClientName = "Braindumper.Webhook";
    private const int MaxResponseSnippetChars = 1024;
    private static readonly HashSet<string> AllowedHttpMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "POST",
        "PUT",
        "PATCH",
        "GET"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ActionPluginsOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WebhookActionPlugin> _logger;

    public WebhookActionPlugin(
        IOptions<ActionPluginsOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<WebhookActionPlugin> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public ActionType ActionType => ActionType.CallWebhook;

    public AutonomyLevel DefaultAutonomy => AutonomyLevel.RequireApproval;

    public Task<ActionValidationResult> ValidateAsync(ActionProposal proposal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        Result<ResolvedWebhookCall> resolved = ResolveAllowedWebhook(proposal);
        ActionValidationResult result = resolved.IsSuccess
            ? ActionValidationResult.Valid()
            : ActionValidationResult.Invalid(resolved.Error.Message);

        return Task.FromResult(result);
    }

    public async Task<Result<ActionExecutionResult>> ExecuteAsync(
        ActionProposal proposal,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        Result<ResolvedWebhookCall> resolved = ResolveAllowedWebhook(proposal);
        if (resolved.IsFailure)
        {
            return Result<ActionExecutionResult>.Failure(resolved.Error);
        }

        ResolvedWebhookCall call = resolved.Value;
        using HttpRequestMessage request = BuildHttpRequest(call, out Result authResult);
        if (authResult.IsFailure)
        {
            return Result<ActionExecutionResult>.Failure(authResult.Error);
        }

        HttpClient httpClient = _httpClientFactory.CreateClient(HttpClientName);
        int timeoutSeconds = Math.Clamp(call.EndpointOptions.TimeoutSeconds, 1, 120);
        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            using HttpResponseMessage response = await httpClient.SendAsync(request, timeoutCts.Token);
            string snippet = await ReadSnippetAsync(response, timeoutCts.Token);

            if (!response.IsSuccessStatusCode)
            {
                return Result<ActionExecutionResult>.Failure(Error.ExternalFailure(
                    "webhook.http_error",
                    $"Webhook '{call.WebhookName}' returned HTTP {(int)response.StatusCode}."));
            }

            string outputJson = JsonSerializer.Serialize(new
            {
                webhookName = call.WebhookName,
                statusCode = (int)response.StatusCode,
                responseSnippet = snippet
            });

            return Result<ActionExecutionResult>.Success(new ActionExecutionResult(
                true,
                $"Webhook '{call.WebhookName}' succeeded with HTTP {(int)response.StatusCode}.",
                outputJson));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Result<ActionExecutionResult>.Failure(Error.ExternalFailure(
                "webhook.timeout",
                $"Webhook '{call.WebhookName}' timed out after {timeoutSeconds}s."));
        }
        catch (HttpRequestException ex)
        {
            ActionsLog.WebhookNetworkError(_logger, call.WebhookName, ex);
            return Result<ActionExecutionResult>.Failure(Error.ExternalFailure(
                "webhook.network_error",
                $"Webhook '{call.WebhookName}' failed: {ex.Message}"));
        }
    }

    private Result<ResolvedWebhookCall> ResolveAllowedWebhook(ActionProposal proposal)
    {
        if (proposal.ActionType != ActionType.CallWebhook)
        {
            return Result<ResolvedWebhookCall>.Failure(
                Error.Validation("webhook.wrong_action_type", $"Expected CallWebhook but got {proposal.ActionType}."));
        }

        WebhookActionPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<WebhookActionPayload>(proposal.PayloadJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            return Result<ResolvedWebhookCall>.Failure(
                Error.Validation("webhook.invalid_json", $"Webhook payload is invalid JSON: {ex.Message}"));
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.WebhookName))
        {
            return Result<ResolvedWebhookCall>.Failure(
                Error.Validation("webhook.missing_name", "Webhook action requires a non-empty webhookName."));
        }

        string webhookName = payload.WebhookName.Trim();
        if (!_options.AllowedWebhooks.TryGetValue(webhookName, out WebhookEndpointOptions? endpointOptions))
        {
            return Result<ResolvedWebhookCall>.Failure(
                Error.Forbidden("webhook.not_allowlisted", $"Webhook '{webhookName}' is not present in AllowedWebhooks."));
        }

        if (!Uri.TryCreate(endpointOptions.Endpoint?.Trim(), UriKind.Absolute, out Uri? endpointUri)
            || (endpointUri.Scheme != Uri.UriSchemeHttp && endpointUri.Scheme != Uri.UriSchemeHttps))
        {
            return Result<ResolvedWebhookCall>.Failure(
                Error.Validation("webhook.invalid_endpoint", $"Allowlisted webhook '{webhookName}' has an invalid endpoint URI."));
        }

        string method = string.IsNullOrWhiteSpace(endpointOptions.Method) ? "POST" : endpointOptions.Method.Trim().ToUpperInvariant();
        if (!AllowedHttpMethods.Contains(method))
        {
            return Result<ResolvedWebhookCall>.Failure(
                Error.Validation("webhook.invalid_method", $"Webhook '{webhookName}' uses unsupported HTTP method '{method}'."));
        }

        return Result<ResolvedWebhookCall>.Success(new ResolvedWebhookCall(webhookName, endpointUri, method, endpointOptions, payload.Body));
    }

    private static HttpRequestMessage BuildHttpRequest(ResolvedWebhookCall call, out Result authResult)
    {
        HttpRequestMessage request = new(new HttpMethod(call.Method), call.EndpointUri);
        authResult = ApplyOptionalAuthHeader(request, call.EndpointOptions);

        if (call.Method != "GET")
        {
            string bodyJson = call.Body.HasValue ? call.Body.Value.GetRawText() : "{}";
            request.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");
        }

        return request;
    }

    private static Result ApplyOptionalAuthHeader(HttpRequestMessage request, WebhookEndpointOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.AuthHeaderName))
        {
            return Result.Success();
        }

        if (string.IsNullOrWhiteSpace(options.AuthHeaderValueEnv))
        {
            return Result.Failure(Error.ExternalFailure(
                "webhook.auth_env_not_configured",
                "Webhook auth header name is configured without AuthHeaderValueEnv."));
        }

        string? secret = Environment.GetEnvironmentVariable(options.AuthHeaderValueEnv);
        if (string.IsNullOrWhiteSpace(secret))
        {
            return Result.Failure(Error.ExternalFailure(
                "webhook.auth_env_missing",
                $"Webhook auth environment variable '{options.AuthHeaderValueEnv}' is not set."));
        }

        request.Headers.TryAddWithoutValidation(options.AuthHeaderName.Trim(), secret);
        return Result.Success();
    }

    private static async Task<string> ReadSnippetAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (body.Length <= MaxResponseSnippetChars)
        {
            return body;
        }

        return body[..MaxResponseSnippetChars];
    }

    private sealed record WebhookActionPayload(string WebhookName, JsonElement? Body = null);

    private sealed record ResolvedWebhookCall(
        string WebhookName,
        Uri EndpointUri,
        string Method,
        WebhookEndpointOptions EndpointOptions,
        JsonElement? Body);
}
