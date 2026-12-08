using System.Net;
using System.Net.Http.Json;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Thoughts;
using Braindumper.IntegrationTests.Infrastructure;

namespace Braindumper.IntegrationTests;

public sealed class DumpIngestionAndPipelineTests
{
    [Fact]
    public async Task PostDump_Returns202Accepted_AndIsIdempotentForSameClientGeneratedId()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        string clientId = "offline-id-" + Guid.NewGuid().ToString("N");
        CreateDumpRequest request = new(
            RawContent: "Krotka notatka offline do zsynchronizowania.",
            ClientGeneratedId: clientId,
            SourceChannel: "pwa");

        HttpResponseMessage firstResponse = await client.PostAsJsonAsync(
            "/api/dumps",
            request,
            IntegrationTestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.Accepted, firstResponse.StatusCode);
        CreateDumpResponse? firstPayload = await firstResponse.Content.ReadFromJsonAsync<CreateDumpResponse>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(firstPayload);
        Assert.NotEqual(Guid.Empty, firstPayload.DumpId);
        Assert.Equal(clientId, firstPayload.ClientGeneratedId);
        Assert.Equal(DumpStatus.Queued, firstPayload.Status);
        Assert.False(firstPayload.IsDuplicate);

        HttpResponseMessage secondResponse = await client.PostAsJsonAsync(
            "/api/dumps",
            request,
            IntegrationTestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.Accepted, secondResponse.StatusCode);
        CreateDumpResponse? secondPayload = await secondResponse.Content.ReadFromJsonAsync<CreateDumpResponse>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(secondPayload);
        Assert.Equal(firstPayload.DumpId, secondPayload.DumpId);
        Assert.True(secondPayload.IsDuplicate);

        List<DumpStatusResponse>? recent = await client.GetFromJsonAsync<List<DumpStatusResponse>>(
            "/api/dumps/recent?limit=10",
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(recent);
        Assert.Equal(1, recent.Count(d => d.ClientGeneratedId == clientId));
    }

    [Fact]
    public async Task DumpProcessingWorker_ProcessesMultiThreadedDump_PersistsVaultAndExposesSurfaceAndSearch()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        CreateDumpRequest request = new(
            RawContent: "MULTITHREAD: Musze przygotowac raport kwartalny, zapamietac FTS5 w SQLite i zapisac zmeczenie po spotkaniach.",
            SourceChannel: "pwa");

        HttpResponseMessage postResponse = await client.PostAsJsonAsync(
            "/api/dumps",
            request,
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.Accepted, postResponse.StatusCode);

        CreateDumpResponse accepted = (await postResponse.Content.ReadFromJsonAsync<CreateDumpResponse>(
            IntegrationTestHelpers.JsonOptions))!;

        DumpStatusResponse? processed = await IntegrationTestHelpers.WaitForDumpProcessedAsync(client, accepted.DumpId);
        Assert.NotNull(processed);
        Assert.Equal(DumpStatus.Processed, processed.Status);
        Assert.Equal(3, processed.Atoms.Count);
        Assert.Contains(processed.Atoms, a => a.Kind == AtomKind.Task && a.VaultRelativePath!.StartsWith("zadania/", StringComparison.Ordinal));
        Assert.Contains(processed.Atoms, a => a.Kind == AtomKind.Knowledge && a.VaultRelativePath!.StartsWith("wiedza/", StringComparison.Ordinal));
        Assert.Contains(processed.Atoms, a => a.Kind == AtomKind.Reflection && a.VaultRelativePath!.StartsWith("dziennik/", StringComparison.Ordinal));

        foreach (DumpAtomSummaryDto atom in processed.Atoms)
        {
            Assert.False(string.IsNullOrWhiteSpace(atom.VaultRelativePath));
            string fullVaultFile = Path.Combine(factory.VaultRootPath, atom.VaultRelativePath!);
            Assert.True(File.Exists(fullVaultFile), $"Expected Vault file at '{fullVaultFile}'.");
        }

        SurfaceResponse? surface = await client.GetFromJsonAsync<SurfaceResponse>(
            "/api/surface?energy=Medium",
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(surface);
        Assert.Contains(surface.FocusItems, item => item.Atom.Title.Contains("raport kwartalny", StringComparison.OrdinalIgnoreCase));

        VaultSearchResponse? search = await client.GetFromJsonAsync<VaultSearchResponse>(
            "/api/vault/search?q=FTS5",
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(search);
        Assert.Contains(search.Hits, hit => hit.Title.Contains("FTS5", StringComparison.OrdinalIgnoreCase));

        string notePath = processed.Atoms.First(a => a.Kind == AtomKind.Knowledge).VaultRelativePath!;
        VaultNoteResponse? note = await client.GetFromJsonAsync<VaultNoteResponse>(
            $"/api/vault/notes/{notePath}",
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(note);
        Assert.Contains("FTS5", note.Content, StringComparison.OrdinalIgnoreCase);

        VaultGraphResponse? graph = await client.GetFromJsonAsync<VaultGraphResponse>(
            "/api/vault/graph",
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(graph);
        Assert.True(graph.Nodes.Count >= 3);
    }

    [Fact]
    public async Task SseStream_PushSubscribe_Health_Cors_AndPathTraversalProtection_WorkEndToEnd()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage healthResponse = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, healthResponse.StatusCode);

        HttpResponseMessage missingApi = await client.GetAsync("/api/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, missingApi.StatusCode);
        Assert.Equal("application/problem+json", missingApi.Content.Headers.ContentType?.MediaType);

        HttpResponseMessage traversal = await client.GetAsync("/api/vault/notes/..%2F..%2Fetc%2Fpasswd");
        Assert.True(traversal.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden);

        HttpResponseMessage systemAccess = await client.GetAsync("/api/vault/notes/.system/rules/any.md");
        Assert.Equal(HttpStatusCode.Forbidden, systemAccess.StatusCode);

        using HttpRequestMessage corsPreflight = new(HttpMethod.Options, "/api/health");
        corsPreflight.Headers.Add("Origin", "http://localhost:5173");
        corsPreflight.Headers.Add("Access-Control-Request-Method", "GET");
        HttpResponseMessage corsResponse = await client.SendAsync(corsPreflight);
        Assert.True(corsResponse.Headers.TryGetValues("Access-Control-Allow-Origin", out IEnumerable<string>? origins));
        Assert.Contains("http://localhost:5173", origins);

        PushSubscriptionRequest pushRequest = new(
            Endpoint: "https://push.example.invalid/subscriptions/123",
            Keys: new PushKeysDto("p256dh-sample-key", "auth-sample-secret"),
            UserAgent: "IntegrationTest/1.0");
        HttpResponseMessage pushResponse = await client.PostAsJsonAsync(
            "/api/push/subscribe",
            pushRequest,
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, pushResponse.StatusCode);

        using CancellationTokenSource sseCts = new(TimeSpan.FromSeconds(10));
        using HttpRequestMessage sseRequest = new(HttpMethod.Get, "/api/events");
        using HttpResponseMessage sseResponse = await client.SendAsync(
            sseRequest,
            HttpCompletionOption.ResponseHeadersRead,
            sseCts.Token);

        Assert.Equal(HttpStatusCode.OK, sseResponse.StatusCode);
        Assert.Equal("text/event-stream", sseResponse.Content.Headers.ContentType?.MediaType);

        await using Stream stream = await sseResponse.Content.ReadAsStreamAsync(sseCts.Token);
        using StreamReader reader = new(stream);

        string? connectedLine = await reader.ReadLineAsync(sseCts.Token);
        Assert.Equal(": connected", connectedLine);

        HttpResponseMessage dumpResp = await client.PostAsJsonAsync(
            "/api/dumps",
            new CreateDumpRequest("Krotki zrzut testujacy SSE."),
            IntegrationTestHelpers.JsonOptions,
            sseCts.Token);
        Assert.Equal(HttpStatusCode.Accepted, dumpResp.StatusCode);

        bool sawDumpEvent = false;
        while (!sseCts.IsCancellationRequested)
        {
            string? line = await reader.ReadLineAsync(sseCts.Token);
            if (line is null)
            {
                break;
            }

            if (line.StartsWith("event: dump.", StringComparison.Ordinal))
            {
                sawDumpEvent = true;
                break;
            }
        }

        Assert.True(sawDumpEvent, "Expected to receive a 'dump.*' event over the SSE stream.");
    }
}
