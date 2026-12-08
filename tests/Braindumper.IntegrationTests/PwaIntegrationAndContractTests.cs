using System.Net;
using System.Text;
using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Thoughts;
using Braindumper.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Braindumper.IntegrationTests;

public sealed class PwaIntegrationAndContractTests
{
    [Fact]
    public async Task GetHealth_Returns200Ok_WithPwaExpectedCamelCasePayload()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using JsonDocument doc = await ReadJsonDocumentAsync(response);
        JsonElement root = doc.RootElement;
        Assert.Equal("ok", root.GetProperty("status").GetString());
        Assert.Equal("ok", root.GetProperty("database").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("defaultAiProvider").GetString()));
        Assert.True(DateTimeOffset.TryParse(root.GetProperty("timestamp").GetString(), out _));
    }

    [Fact]
    public async Task FullPwaLifecycle_DumpSurfaceCompleteAndProfile_SerializesStringEnumsAndPwaFields()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        (Guid dumpId, DumpStatusResponse processed) = await SubmitMultiThreadDumpAndWaitAsync(client);
        Guid taskAtomId = processed.Atoms.First(a => a.Kind == AtomKind.Task).Id;
        Guid knowledgeAtomId = processed.Atoms.First(a => a.Kind == AtomKind.Knowledge).Id;

        await MakeKnowledgeReviewDueAsync(factory, knowledgeAtomId);

        await VerifySurfaceJsonContractAsync(client, taskAtomId, knowledgeAtomId);
        await VerifyCompleteAtomJsonContractAsync(client, taskAtomId);
        await VerifyProfileAndStateJsonContractAsync(client, dumpId);
    }

    [Fact]
    public async Task SpaFallbackToIndexHtml_ServesPwaRootAndClientRoutes_WhileUnknownApiReturnsProblemDetails()
    {
        string? tempWebRoot = null;
        string apiWwwroot = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Braindumper.Api", "wwwroot"));

        string? webRootOverride = null;
        if (!File.Exists(Path.Combine(apiWwwroot, "index.html")))
        {
            tempWebRoot = CreateSyntheticPwaWebRoot();
            webRootOverride = tempWebRoot;
        }

        try
        {
            using BraindumperApiFactory factory = new(webRootPath: webRootOverride);
            using HttpClient client = factory.CreateClient();

            await AssertHtmlIndexResponseAsync(client, "/");
            await AssertHtmlIndexResponseAsync(client, "/surface");
            await AssertHtmlIndexResponseAsync(client, "/profile/rules/history");

            HttpResponseMessage manifestResp = await client.GetAsync("/manifest.webmanifest");
            Assert.Equal(HttpStatusCode.OK, manifestResp.StatusCode);

            HttpResponseMessage missingApiResp = await client.GetAsync("/api/nonexistent-contract-check");
            Assert.Equal(HttpStatusCode.NotFound, missingApiResp.StatusCode);
            Assert.Equal("application/problem+json", missingApiResp.Content.Headers.ContentType?.MediaType);

            using JsonDocument problemDoc = await ReadJsonDocumentAsync(missingApiResp);
            Assert.Equal("api.endpoint_not_found", problemDoc.RootElement.GetProperty("errorCode").GetString());
            Assert.False(string.IsNullOrWhiteSpace(problemDoc.RootElement.GetProperty("traceId").GetString()));
        }
        finally
        {
            if (tempWebRoot is not null && Directory.Exists(tempWebRoot))
            {
                Directory.Delete(tempWebRoot, recursive: true);
            }
        }
    }

    private static async Task<(Guid DumpId, DumpStatusResponse Processed)> SubmitMultiThreadDumpAndWaitAsync(
        HttpClient client)
    {
        string rawPayload = """
            {
              "rawContent": "MULTITHREAD: Przygotowac raport kwartalny, zapamietac FTS5 w SQLite i zapisac zmeczenie.",
              "clientGeneratedId": "pwa-contract-001",
              "sourceChannel": "pwa",
              "selfReportedEnergy": "Medium"
            }
            """;

        using StringContent content = new(rawPayload, Encoding.UTF8, "application/json");
        HttpResponseMessage postResp = await client.PostAsync("/api/dumps", content);
        Assert.Equal(HttpStatusCode.Accepted, postResp.StatusCode);

        using JsonDocument createdDoc = await ReadJsonDocumentAsync(postResp);
        JsonElement createdRoot = createdDoc.RootElement;
        Assert.Equal(JsonValueKind.String, createdRoot.GetProperty("status").ValueKind);
        Assert.Equal("Queued", createdRoot.GetProperty("status").GetString());
        Assert.Equal("pwa-contract-001", createdRoot.GetProperty("clientGeneratedId").GetString());
        Assert.False(createdRoot.GetProperty("isDuplicate").GetBoolean());

        Guid dumpId = createdRoot.GetProperty("dumpId").GetGuid();
        DumpStatusResponse? processed = await IntegrationTestHelpers.WaitForDumpProcessedAsync(client, dumpId);
        Assert.NotNull(processed);
        Assert.Equal(DumpStatus.Processed, processed.Status);

        return (dumpId, processed);
    }

    private static async Task MakeKnowledgeReviewDueAsync(BraindumperApiFactory factory, Guid knowledgeAtomId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IThoughtAtomRepository atomRepo = scope.ServiceProvider.GetRequiredService<IThoughtAtomRepository>();
        ThoughtAtom? atom = await atomRepo.GetByIdAsync(knowledgeAtomId);
        Assert.NotNull(atom);

        SpacedRepetitionState dueState = SpacedRepetitionState.Rehydrate(
            easeFactor: SpacedRepetitionState.DefaultEaseFactor,
            intervalDays: 1,
            repetitions: 1,
            nextReviewAt: DateTimeOffset.UtcNow.AddMinutes(-5),
            lastReviewedAt: DateTimeOffset.UtcNow.AddDays(-1)).Value;

        ThoughtAtom rehydrated = ThoughtAtom.Rehydrate(new ThoughtAtomSnapshot(
            Id: atom.Id,
            SourceDumpId: atom.SourceDumpId,
            Kind: atom.Kind,
            Title: atom.Title,
            NormalizedContent: atom.NormalizedContent,
            Tags: atom.Tags,
            Metadata: atom.Metadata,
            LifecycleState: atom.LifecycleState,
            DeferCount: atom.DeferCount,
            SpacedRepetition: dueState,
            VaultLocation: atom.VaultLocation,
            CreatedAt: atom.CreatedAt,
            UpdatedAt: atom.UpdatedAt,
            CompletedAt: atom.CompletedAt,
            DeferredUntil: atom.DeferredUntil));

        await atomRepo.UpsertAsync(rehydrated);
    }

    private static async Task VerifySurfaceJsonContractAsync(
        HttpClient client,
        Guid taskAtomId,
        Guid knowledgeAtomId)
    {
        HttpResponseMessage surfaceResp = await client.GetAsync("/api/surface?energy=Medium");
        Assert.Equal(HttpStatusCode.OK, surfaceResp.StatusCode);

        using JsonDocument surfaceDoc = await ReadJsonDocumentAsync(surfaceResp);
        JsonElement root = surfaceDoc.RootElement;

        AssertStringEnum(root, "effectiveEnergy", "Medium");
        Assert.Equal(JsonValueKind.String, root.GetProperty("focusMode").ValueKind);

        JsonElement taskItem = root.GetProperty("focusItems")
            .EnumerateArray()
            .Single(item => item.GetProperty("atom").GetProperty("id").GetGuid() == taskAtomId);

        JsonElement atomEl = taskItem.GetProperty("atom");
        AssertStringEnum(atomEl, "kind", "Task");
        AssertStringEnum(atomEl, "lifecycleState", "Active");

        JsonElement metadataEl = atomEl.GetProperty("metadata");
        AssertStringEnum(metadataEl, "activationFriction", "Medium");
        AssertStringEnum(metadataEl, "requiredEnergy", "Medium");
        AssertStringEnum(metadataEl, "urgency", "Soon");
        Assert.False(string.IsNullOrWhiteSpace(metadataEl.GetProperty("microStep").GetString()));
        Assert.True(metadataEl.TryGetProperty("mnemonicCue", out _));
        Assert.Equal(JsonValueKind.Number, metadataEl.GetProperty("emotionalValence").ValueKind);
        Assert.Equal(JsonValueKind.Number, metadataEl.GetProperty("arousal").ValueKind);

        JsonElement reviewCard = root.GetProperty("dueReviews")
            .EnumerateArray()
            .Single(card => card.GetProperty("atomId").GetGuid() == knowledgeAtomId);
        Assert.Contains("unicode61", reviewCard.GetProperty("mnemonicCue").GetString(), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task VerifyCompleteAtomJsonContractAsync(HttpClient client, Guid taskAtomId)
    {
        HttpResponseMessage completeResp = await client.PostAsync($"/api/atoms/{taskAtomId}/complete", content: null);
        Assert.Equal(HttpStatusCode.OK, completeResp.StatusCode);

        using JsonDocument completeDoc = await ReadJsonDocumentAsync(completeResp);
        JsonElement root = completeDoc.RootElement;
        Assert.Equal(taskAtomId, root.GetProperty("atomId").GetGuid());
        AssertStringEnum(root, "lifecycleState", "Completed");
        Assert.Equal(JsonValueKind.Number, root.GetProperty("deferCount").ValueKind);
        Assert.Equal(JsonValueKind.False, root.GetProperty("hasChronicAvoidanceSignal").ValueKind);
    }

    private static async Task VerifyProfileAndStateJsonContractAsync(HttpClient client, Guid dumpId)
    {
        string statePayload = """
            {
              "energyLevel": "Low",
              "overloadScore": 0.6,
              "focusMode": "LightTasks"
            }
            """;
        using StringContent content = new(statePayload, Encoding.UTF8, "application/json");
        HttpResponseMessage updateResp = await client.PostAsync("/api/profile/state", content);
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        using JsonDocument updatedStateDoc = await ReadJsonDocumentAsync(updateResp);
        AssertStringEnum(updatedStateDoc.RootElement, "energyLevel", "Low");
        AssertStringEnum(updatedStateDoc.RootElement, "focusMode", "LightTasks");
        AssertStringEnum(updatedStateDoc.RootElement, "source", "Explicit");

        HttpResponseMessage profileResp = await client.GetAsync("/api/profile");
        Assert.Equal(HttpStatusCode.OK, profileResp.StatusCode);

        using JsonDocument profileDoc = await ReadJsonDocumentAsync(profileResp);
        JsonElement root = profileDoc.RootElement;
        JsonElement currentState = root.GetProperty("currentState");
        AssertStringEnum(currentState, "energyLevel", "Low");
        AssertStringEnum(currentState, "focusMode", "LightTasks");
        AssertStringEnum(currentState, "source", "Explicit");
        Assert.Equal(JsonValueKind.False, currentState.GetProperty("isOverwhelmed").ValueKind);

        JsonElement metaRulePolicy = root.GetProperty("autonomyPolicies")
            .EnumerateArray()
            .Single(p => string.Equals(p.GetProperty("actionType").GetString(), "UpsertAdaptationRule", StringComparison.Ordinal));
        AssertStringEnum(metaRulePolicy, "level", "RequireApproval");

        HttpResponseMessage dumpStatusResp = await client.GetAsync($"/api/dumps/{dumpId}");
        Assert.Equal(HttpStatusCode.OK, dumpStatusResp.StatusCode);
        using JsonDocument dumpDoc = await ReadJsonDocumentAsync(dumpStatusResp);
        AssertStringEnum(dumpDoc.RootElement, "status", "Processed");
    }

    private static async Task AssertHtmlIndexResponseAsync(HttpClient client, string path)
    {
        HttpResponseMessage response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string body = await response.Content.ReadAsStringAsync();
        Assert.Contains("<div id=\"root\">", body, StringComparison.OrdinalIgnoreCase);
    }

    private static void AssertStringEnum(JsonElement element, string propertyName, string expectedValue)
    {
        JsonElement property = element.GetProperty(propertyName);
        Assert.Equal(JsonValueKind.String, property.ValueKind);
        Assert.Equal(expectedValue, property.GetString());
    }

    private static async Task<JsonDocument> ReadJsonDocumentAsync(HttpResponseMessage response)
    {
        string json = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(json);
    }

    private static string CreateSyntheticPwaWebRoot()
    {
        string path = Path.Combine(Path.GetTempPath(), "braindumper-webroot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "index.html"), "<!doctype html><html><body><div id=\"root\"></div></body></html>");
        File.WriteAllText(Path.Combine(path, "manifest.webmanifest"), """{"name":"braindumper","short_name":"braindumper"}""");
        return path;
    }
}
