using System.Net.Http.Headers;
using System.Text;
using Braindumper.Application.Options;
using Braindumper.Domain.Common;
using Microsoft.Extensions.Logging;

namespace Braindumper.Infrastructure.Actions;

internal sealed class CalDavEventUploader
{
    public const string HttpClientName = "Braindumper.CalDav";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger _logger;

    public CalDavEventUploader(IHttpClientFactory httpClientFactory, ILogger logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<Result<string>> UploadAsync(
        CalendarPluginOptions options,
        string uid,
        string icsContent,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(options.CalDavEndpoint?.Trim(), UriKind.Absolute, out Uri? baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            return Result<string>.Failure(
                Error.Validation("calendar.invalid_caldav_endpoint", "Skonfigurowany adres CalDAV nie jest poprawnym URI HTTP/HTTPS."));
        }

        string baseUrl = baseUri.AbsoluteUri.EndsWith('/') ? baseUri.AbsoluteUri : baseUri.AbsoluteUri + "/";
        Uri resourceUri = new(new Uri(baseUrl), Uri.EscapeDataString(uid) + ".ics");

        using HttpRequestMessage request = new(HttpMethod.Put, resourceUri)
        {
            Content = new StringContent(icsContent, Encoding.UTF8, "text/calendar")
        };

        Result authResult = ApplyBasicAuthIfConfigured(request, options);
        if (authResult.IsFailure)
        {
            return Result<string>.Failure(authResult.Error);
        }

        HttpClient httpClient = _httpClientFactory.CreateClient(HttpClientName);
        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(Timeout);

        try
        {
            using HttpResponseMessage response = await httpClient.SendAsync(request, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return Result<string>.Failure(Error.ExternalFailure(
                    "calendar.caldav_http_error",
                    $"Żądanie CalDAV PUT zakończyło się błędem HTTP {(int)response.StatusCode}."));
            }

            return Result<string>.Success(resourceUri.AbsoluteUri);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Result<string>.Failure(Error.ExternalFailure("calendar.caldav_timeout", "Przekroczono czas oczekiwania na żądanie CalDAV PUT."));
        }
        catch (HttpRequestException ex)
        {
            ActionsLog.CalDavNetworkError(_logger, resourceUri, ex);
            return Result<string>.Failure(Error.ExternalFailure("calendar.caldav_network_error", $"Błąd sieci CalDAV PUT: {ex.Message}"));
        }
    }

    private static Result ApplyBasicAuthIfConfigured(HttpRequestMessage request, CalendarPluginOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.CalDavUsername))
        {
            return Result.Success();
        }

        string? password = string.IsNullOrWhiteSpace(options.CalDavPasswordEnv)
            ? null
            : Environment.GetEnvironmentVariable(options.CalDavPasswordEnv);

        if (string.IsNullOrWhiteSpace(password))
        {
            return Result.Failure(Error.ExternalFailure(
                "calendar.caldav_credentials_missing",
                $"Zmienna środowiskowa hasła CalDAV '{options.CalDavPasswordEnv}' nie jest ustawiona."));
        }

        string rawCredentials = $"{options.CalDavUsername.Trim()}:{password}";
        string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(rawCredentials));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", encoded);
        return Result.Success();
    }
}
