using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Thoughts;

namespace Braindumper.IntegrationTests.Infrastructure;

internal static class IntegrationTestHelpers
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task<T> WaitUntilAsync<T>(
        Func<Task<T>> probe,
        Func<T, bool> predicate,
        TimeSpan? timeout = null,
        TimeSpan? pollInterval = null)
    {
        TimeSpan effectiveTimeout = timeout ?? TimeSpan.FromSeconds(10);
        TimeSpan effectiveInterval = pollInterval ?? TimeSpan.FromMilliseconds(50);
        DateTimeOffset deadline = DateTimeOffset.UtcNow + effectiveTimeout;

        T lastValue = await probe();
        while (!predicate(lastValue) && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(effectiveInterval);
            lastValue = await probe();
        }

        return lastValue;
    }

    public static Task<DumpStatusResponse?> WaitForDumpProcessedAsync(
        HttpClient client,
        Guid dumpId,
        TimeSpan? timeout = null) =>
        WaitUntilAsync(
            async () => await client.GetFromJsonAsync<DumpStatusResponse>($"/api/dumps/{dumpId}", JsonOptions),
            status => status is not null && status.Status == DumpStatus.Processed,
            timeout);
}
