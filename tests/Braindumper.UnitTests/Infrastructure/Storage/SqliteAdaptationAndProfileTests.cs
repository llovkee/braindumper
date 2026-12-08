using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Braindumper.Infrastructure.Persistence;

namespace Braindumper.UnitTests.Infrastructure.Storage;

public sealed class SqliteAdaptationAndProfileTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);

    private readonly TempSqliteDatabaseFixture _db = new();

    public Task InitializeAsync() => _db.InitializeAsync();

    public Task DisposeAsync() => _db.DisposeAsync();

    [Fact]
    public async Task AdaptationRules_ShouldPersistVersionsAndSupportRollback()
    {
        SqliteUserProfileRepository repo = new(_db.ConnectionFactory);

        AdaptationRule rule = AdaptationRule.Create(
            name: "Evening Wind-Down",
            triggerDescription: "After 20:00",
            instructions: "Only show gentle low-energy tasks.",
            now: Now,
            approvedAt: Now).Value;

        AdaptationRuleVersion v1 = rule.ToVersionSnapshot("Initial rule creation", approvedByUser: true);
        Assert.True((await repo.SaveRuleWithVersionAsync(rule, v1)).IsSuccess);

        Result<AdaptationRuleVersion> v2Result = rule.ApplyRevision(
            name: "Evening Wind-Down",
            triggerDescription: "After 19:00",
            instructions: "Show maximum 2 low-energy micro-steps.",
            changeSummary: "Start earlier at 19:00",
            now: Now.AddHours(1),
            approvedByUser: true);
        Assert.True(v2Result.IsSuccess);
        Assert.True((await repo.SaveRuleWithVersionAsync(rule, v2Result.Value)).IsSuccess);

        IReadOnlyList<AdaptationRuleVersion> historyBeforeRollback = await repo.GetRuleVersionsAsync(rule.Id);
        Assert.Equal(2, historyBeforeRollback.Count);
        Assert.Equal(1, historyBeforeRollback[0].Version);
        Assert.Equal(2, historyBeforeRollback[1].Version);

        Result<AdaptationRuleVersion> v3Rollback = rule.RestoreFromVersion(historyBeforeRollback[0], Now.AddHours(2));
        Assert.True(v3Rollback.IsSuccess);
        Assert.True((await repo.SaveRuleWithVersionAsync(rule, v3Rollback.Value)).IsSuccess);

        AdaptationRule? loadedRule = await repo.GetRuleByNameAsync("evening wind-down");
        IReadOnlyList<AdaptationRuleVersion> fullHistory = await repo.GetRuleVersionsAsync(rule.Id);

        Assert.NotNull(loadedRule);
        Assert.Equal(3, loadedRule.Version);
        Assert.Equal("After 20:00", loadedRule.TriggerDescription);
        Assert.Equal("Only show gentle low-energy tasks.", loadedRule.Instructions);
        Assert.Equal(3, fullHistory.Count);
        Assert.Equal("Przywrócenie wersji 1", fullHistory[2].ChangeSummary);
    }

    [Fact]
    public async Task UserProfileRepository_ShouldPersistStateTraitsEventsAndDefaultRequireApprovalPolicies()
    {
        SqliteUserProfileRepository repo = new(_db.ConnectionFactory);

        // Default autonomy policy must be RequireApproval
        AutonomyPolicy defaultPolicy = await repo.GetAutonomyPolicyAsync(ActionType.RunLocalScript);
        Assert.Equal(AutonomyLevel.RequireApproval, defaultPolicy.Level);

        AutonomyPolicy updatedPolicy = defaultPolicy
            .RecordApproval(Now)
            .RecordApproval(Now.AddMinutes(1))
            .RecordApproval(Now.AddMinutes(2))
            .RecordApproval(Now.AddMinutes(3))
            .RecordApproval(Now.AddMinutes(4));
        Assert.True(updatedPolicy.SuggestedUpgradeAvailable);
        Assert.True((await repo.UpsertAutonomyPolicyAsync(updatedPolicy)).IsSuccess);

        // Cognitive state persistence
        CognitiveStateSnapshot overwhelmed = CognitiveStateSnapshot.Create(
            EnergyLevel.Overwhelmed,
            0.85,
            FocusMode.Recovery,
            Now.AddMinutes(5),
            CognitiveStateSource.Explicit).Value;
        Assert.True((await repo.SaveCurrentStateAsync(overwhelmed)).IsSuccess);

        // Behavioral traits + override
        BehavioralTrait trait = BehavioralTrait.Create(
            "peak_focus_window",
            "09:00-11:30",
            0.78,
            "High completion rate in morning sessions.",
            Now).Value;
        Assert.True((await repo.UpsertTraitAsync(trait)).IsSuccess);

        trait.ApplyUserOverride(TraitOverrideState.Pinned, "08:30-11:00", Now.AddMinutes(10));
        Assert.True((await repo.UpsertTraitAsync(trait)).IsSuccess);

        // Behavioral events
        BehavioralEvent ev = BehavioralEvent.Create(
            BehavioralEventType.AtomDeferred,
            Now.AddMinutes(12),
            Guid.NewGuid(),
            "{\"reason\":\"low_energy\"}").Value;
        Assert.True((await repo.AppendEventAsync(ev)).IsSuccess);

        UserProfile profile = await repo.GetProfileAsync();
        Assert.True(profile.CurrentState.IsOverwhelmed);
        Assert.Equal(FocusMode.Recovery, profile.CurrentState.FocusMode);
        Assert.Equal(Enum.GetValues<ActionType>().Length, profile.AutonomyPolicies.Count);

        AutonomyPolicy scriptPolicy = profile.AutonomyPolicies.Single(p => p.ActionType == ActionType.RunLocalScript);
        Assert.Equal(5, scriptPolicy.ApprovalCount);
        Assert.True(scriptPolicy.SuggestedUpgradeAvailable);

        BehavioralTrait? loadedTrait = await repo.GetTraitByKeyAsync("PEAK_FOCUS_WINDOW");
        Assert.NotNull(loadedTrait);
        Assert.Equal(TraitOverrideState.Pinned, loadedTrait.OverrideState);
        Assert.Equal("08:30-11:00", loadedTrait.Value);

        IReadOnlyList<BehavioralEvent> recentEvents = await repo.GetRecentEventsAsync(Now.AddMinutes(10));
        Assert.Single(recentEvents);
        Assert.Equal(BehavioralEventType.AtomDeferred, recentEvents[0].EventType);
    }
}
