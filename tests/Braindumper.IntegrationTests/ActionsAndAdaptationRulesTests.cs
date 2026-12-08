using System.Net;
using System.Net.Http.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;
using Braindumper.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Braindumper.IntegrationTests;

public sealed class ActionsAndAdaptationRulesTests
{
    [Fact]
    public async Task ApproveActionProposal_Level3bCalendarEvent_ExecutesPluginAndExportsIcsFile()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage postResp = await client.PostAsJsonAsync(
            "/api/dumps",
            new CreateDumpRequest("CALENDAR_ACTION: Zaplanuj przeglad architektury na jutro o 10:00."),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.Accepted, postResp.StatusCode);

        CreateDumpResponse accepted = (await postResp.Content.ReadFromJsonAsync<CreateDumpResponse>(
            IntegrationTestHelpers.JsonOptions))!;
        DumpStatusResponse? processed = await IntegrationTestHelpers.WaitForDumpProcessedAsync(client, accepted.DumpId);
        Assert.NotNull(processed);
        Assert.Equal(DumpStatus.Processed, processed.Status);

        List<ActionProposalDto>? pending = await client.GetFromJsonAsync<List<ActionProposalDto>>(
            "/api/actions?status=PendingApproval",
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(pending);
        ActionProposalDto calendarProposal = Assert.Single(
            pending,
            p => p.ActionType == ActionType.CreateCalendarEvent);

        HttpResponseMessage approveResp = await client.PostAsJsonAsync(
            $"/api/actions/{calendarProposal.Id}/approve",
            new ApproveActionRequest(),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveResp.StatusCode);

        ActionProposalDto? executed = await approveResp.Content.ReadFromJsonAsync<ActionProposalDto>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(executed);
        Assert.Equal(ActionProposalStatus.Executed, executed.Status);
        Assert.NotNull(executed.ExecutedAt);

        string calendarDir = Path.Combine(factory.VaultRootPath, ".system", "calendar");
        Assert.True(Directory.Exists(calendarDir));
        Assert.NotEmpty(Directory.GetFiles(calendarDir, "*.ics"));
    }

    [Fact]
    public async Task ApproveUpsertAdaptationRule_ThenUpdateRollbackAndToggle_WorksEndToEnd()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        // Propose and approve v1 of "Folder spotkan"
        ActionProposalDto v1Proposal = await SubmitMetaRuleAndGetPendingProposalAsync(
            client,
            "META_RULE_V1: Od teraz zapisuj notatki ze spotkan w folderze spotkania/.");
        Assert.False(string.IsNullOrWhiteSpace(v1Proposal.DiffPreview));

        HttpResponseMessage approveV1Resp = await client.PostAsJsonAsync(
            $"/api/actions/{v1Proposal.Id}/approve",
            new ApproveActionRequest(),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveV1Resp.StatusCode);

        UserProfileDto? profileAfterV1 = await client.GetFromJsonAsync<UserProfileDto>(
            "/api/profile",
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(profileAfterV1);
        AdaptationRuleDto ruleV1 = Assert.Single(
            profileAfterV1.ExplicitRules,
            r => string.Equals(r.Name, "Folder spotkan", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, ruleV1.Version);
        string v1Instructions = ruleV1.Instructions;

        // Propose and approve v2 update
        ActionProposalDto v2Proposal = await SubmitMetaRuleAndGetPendingProposalAsync(
            client,
            "META_RULE_V2: Zaktualizuj regule spotkan i dodaj 3 punkty akcji.");
        HttpResponseMessage approveV2Resp = await client.PostAsJsonAsync(
            $"/api/actions/{v2Proposal.Id}/approve",
            new ApproveActionRequest(),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveV2Resp.StatusCode);

        UserProfileDto? profileAfterV2 = await client.GetFromJsonAsync<UserProfileDto>(
            "/api/profile",
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(profileAfterV2);
        AdaptationRuleDto ruleV2 = Assert.Single(profileAfterV2.ExplicitRules, r => r.Id == ruleV1.Id);
        Assert.Equal(2, ruleV2.Version);
        Assert.NotEqual(v1Instructions, ruleV2.Instructions);

        // Rollback to v1
        HttpResponseMessage rollbackResp = await client.PostAsJsonAsync(
            $"/api/profile/rules/{ruleV1.Id}/rollback",
            new RollbackRuleRequest(TargetVersion: 1),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, rollbackResp.StatusCode);

        AdaptationRuleDto? rolledBack = await rollbackResp.Content.ReadFromJsonAsync<AdaptationRuleDto>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(rolledBack);
        Assert.Equal(3, rolledBack.Version);
        Assert.Equal(v1Instructions, rolledBack.Instructions);
        Assert.Equal(3, rolledBack.Versions.Count);

        // Toggle rule off via PUT /api/profile/rules/{id}/toggle
        HttpResponseMessage toggleResp = await client.PutAsJsonAsync(
            $"/api/profile/rules/{ruleV1.Id}/toggle",
            new { isEnabled = false },
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, toggleResp.StatusCode);

        AdaptationRuleDto? toggled = await toggleResp.Content.ReadFromJsonAsync<AdaptationRuleDto>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(toggled);
        Assert.False(toggled.IsEnabled);
    }

    [Fact]
    public async Task RejectActionAndOverrideTrait_UpdateProposalStatusAndUserTrait()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        ActionProposalDto proposal = await SubmitMetaRuleAndGetPendingProposalAsync(
            client,
            "META_RULE_V1: Propozycja reguly do odrzucenia.");

        HttpResponseMessage rejectResp = await client.PostAsJsonAsync(
            $"/api/actions/{proposal.Id}/reject",
            new RejectActionRequest("Nie potrzebuje tej reguly."),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, rejectResp.StatusCode);

        ActionProposalDto? rejected = await rejectResp.Content.ReadFromJsonAsync<ActionProposalDto>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(rejected);
        Assert.Equal(ActionProposalStatus.Rejected, rejected.Status);

        Guid traitId;
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            IUserProfileRepository repo = scope.ServiceProvider.GetRequiredService<IUserProfileRepository>();
            BehavioralTrait trait = BehavioralTrait.Create(
                "PeakFocusHours",
                "09:00-12:00",
                0.7,
                "Inferred locally.",
                DateTimeOffset.UtcNow).Value;
            await repo.UpsertTraitAsync(trait);
            traitId = trait.Id;
        }

        HttpResponseMessage traitResp = await client.PutAsJsonAsync(
            $"/api/profile/traits/{traitId}",
            new UpdateTraitOverrideRequest(TraitOverrideState.Pinned, "10:00-13:00"),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, traitResp.StatusCode);

        BehavioralTraitDto? updatedTrait = await traitResp.Content.ReadFromJsonAsync<BehavioralTraitDto>(
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(updatedTrait);
        Assert.Equal(TraitOverrideState.Pinned, updatedTrait.OverrideState);
        Assert.Equal("10:00-13:00", updatedTrait.Value);
    }

    [Fact]
    public async Task UpdateAutonomyPolicy_UpsertAdaptationRuleToAuto_Returns403Forbidden()
    {
        using BraindumperApiFactory factory = new();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PutAsJsonAsync(
            "/api/actions/policies/UpsertAdaptationRule",
            new UpdateAutonomyPolicyRequest(AutonomyLevel.Auto),
            IntegrationTestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private static async Task<ActionProposalDto> SubmitMetaRuleAndGetPendingProposalAsync(
        HttpClient client,
        string content)
    {
        HttpResponseMessage postResp = await client.PostAsJsonAsync(
            "/api/dumps",
            new CreateDumpRequest(content),
            IntegrationTestHelpers.JsonOptions);
        Assert.Equal(HttpStatusCode.Accepted, postResp.StatusCode);

        CreateDumpResponse accepted = (await postResp.Content.ReadFromJsonAsync<CreateDumpResponse>(
            IntegrationTestHelpers.JsonOptions))!;
        DumpStatusResponse? processed = await IntegrationTestHelpers.WaitForDumpProcessedAsync(client, accepted.DumpId);
        Assert.NotNull(processed);
        Assert.Equal(DumpStatus.Processed, processed.Status);

        List<ActionProposalDto>? pending = await client.GetFromJsonAsync<List<ActionProposalDto>>(
            "/api/actions?status=PendingApproval",
            IntegrationTestHelpers.JsonOptions);
        Assert.NotNull(pending);

        return pending.First(p => p.ActionType == ActionType.UpsertAdaptationRule);
    }
}
