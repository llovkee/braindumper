using System.Net;
using System.Net.Http.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;
using Braindumper.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Braindumper.IntegrationTests;

public sealed class SurfacingAndAtomsTests
{
    [Fact]
    public async Task GetSurface_WhenEnergyIsOverwhelmed_ReturnsMaxTwoMicroStepsAndNoDueReviews()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage postResponse = await client.PostAsJsonAsync(
            "/api/dumps",
            new CreateDumpRequest("OVERWHELM_MIX: Lista zadan o roznym tarciu i energii."),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.Accepted, postResponse.StatusCode);

        CreateDumpResponse accepted = (await postResponse.Content.ReadFromJsonAsync<CreateDumpResponse>(
            IntegrationTestHelpers.JsonOptions))!;
        DumpStatusResponse? processed = await IntegrationTestHelpers.WaitForDumpProcessedAsync(client, accepted.DumpId);
        Assert.NotNull(processed);
        Assert.Equal(DumpStatus.Processed, processed.Status);

        SurfaceResponse? overwhelmedSurface = await client.GetFromJsonAsync<SurfaceResponse>(
            "/api/surface?energy=Overwhelmed",
            IntegrationTestHelpers.JsonOptions);

        Assert.NotNull(overwhelmedSurface);
        Assert.Equal(EnergyLevel.Overwhelmed, overwhelmedSurface.EffectiveEnergy);
        Assert.Equal(FocusMode.Recovery, overwhelmedSurface.FocusMode);
        Assert.InRange(overwhelmedSurface.FocusItems.Count, 1, 2);
        Assert.Empty(overwhelmedSurface.DueReviews);
        Assert.All(overwhelmedSurface.FocusItems, item => Assert.True(item.ShowMicroStepOnly));
        Assert.DoesNotContain(
            overwhelmedSurface.FocusItems,
            item => item.Atom.Title.Contains("Ciezka migracja", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AtomLifecycleEndpoints_DeferCompleteArchiveAndSm2Review_PersistChanges()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage postResponse = await client.PostAsJsonAsync(
            "/api/dumps",
            new CreateDumpRequest("MULTITHREAD: Zadanie i karta wiedzy do testu cyklu zycia."),
            IntegrationTestHelpers.JsonOptions);
        CreateDumpResponse accepted = (await postResponse.Content.ReadFromJsonAsync<CreateDumpResponse>(
            IntegrationTestHelpers.JsonOptions))!;

        DumpStatusResponse? processed = await IntegrationTestHelpers.WaitForDumpProcessedAsync(client, accepted.DumpId);
        Assert.NotNull(processed);

        Guid taskAtomId = processed.Atoms.First(a => a.Kind == AtomKind.Task).Id;
        Guid knowledgeAtomId = processed.Atoms.First(a => a.Kind == AtomKind.Knowledge).Id;

        AtomActionResponse? deferResponse = null;
        for (int i = 0; i < ThoughtAtom.AvoidanceDeferThreshold; i++)
        {
            HttpResponseMessage resp = await client.PostAsJsonAsync(
                $"/api/atoms/{taskAtomId}/defer",
                new DeferAtomRequest(),
                IntegrationTestHelpers.JsonOptions);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            deferResponse = await resp.Content.ReadFromJsonAsync<AtomActionResponse>(IntegrationTestHelpers.JsonOptions);
        }

        Assert.NotNull(deferResponse);
        Assert.Equal(AtomLifecycleState.Deferred, deferResponse.LifecycleState);
        Assert.Equal(ThoughtAtom.AvoidanceDeferThreshold, deferResponse.DeferCount);
        Assert.True(deferResponse.HasChronicAvoidanceSignal);

        HttpResponseMessage completeResp = await client.PostAsync($"/api/atoms/{taskAtomId}/complete", content: null);
        Assert.Equal(HttpStatusCode.OK, completeResp.StatusCode);
        AtomActionResponse? completed = await completeResp.Content.ReadFromJsonAsync<AtomActionResponse>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(completed);
        Assert.Equal(AtomLifecycleState.Completed, completed.LifecycleState);

        HttpResponseMessage reviewResp = await client.PostAsJsonAsync(
            $"/api/atoms/{knowledgeAtomId}/review",
            new ReviewAtomRequest(Quality: 4),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, reviewResp.StatusCode);
        AtomActionResponse? reviewed = await reviewResp.Content.ReadFromJsonAsync<AtomActionResponse>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(reviewed);
        Assert.NotNull(reviewed.SpacedRepetition);
        Assert.Equal(1, reviewed.SpacedRepetition.Repetitions);

        HttpResponseMessage archiveResp = await client.PostAsync($"/api/atoms/{knowledgeAtomId}/archive", content: null);
        Assert.Equal(HttpStatusCode.OK, archiveResp.StatusCode);
        AtomActionResponse? archived = await archiveResp.Content.ReadFromJsonAsync<AtomActionResponse>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(archived);
        Assert.Equal(AtomLifecycleState.Archived, archived.LifecycleState);

        HttpResponseMessage stateResp = await client.PostAsJsonAsync(
            "/api/profile/state",
            new UpdateCognitiveStateRequest(EnergyLevel.Low, OverloadScore: 0.6, FocusMode: FocusMode.LightTasks),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, stateResp.StatusCode);
        CognitiveStateDto? updatedState = await stateResp.Content.ReadFromJsonAsync<CognitiveStateDto>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(updatedState);
        Assert.Equal(EnergyLevel.Low, updatedState.EnergyLevel);
        Assert.Equal(CognitiveStateSource.Explicit, updatedState.Source);

        using IServiceScope scope = factory.Services.CreateScope();
        IUserProfileRepository profileRepo = scope.ServiceProvider.GetRequiredService<IUserProfileRepository>();
        UserProfile profile = await profileRepo.GetProfileAsync();
        Assert.True(profile.ExplicitRules.Count >= 3);
    }
}
