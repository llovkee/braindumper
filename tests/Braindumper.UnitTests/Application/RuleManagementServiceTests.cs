using Braindumper.Application.Abstractions;
using Braindumper.Application.Adaptation;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using NSubstitute;

namespace Braindumper.UnitTests.Application;

public sealed class RuleManagementServiceTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 8, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProposeUpsertAsync_ShouldGenerateUnifiedDiffAndNotMutateRules()
    {
        AdaptationRule existing = AdaptationRule.Create(
            "Meetings Folder",
            "When user mentions a meeting",
            "Save notes under meetings/",
            FixedNow.AddDays(-2),
            approvedAt: FixedNow.AddDays(-2)).Value;

        RuleTestHarness harness = new(FixedNow);
        harness.ProfileRepository.GetRuleByNameAsync("Meetings Folder", Arg.Any<CancellationToken>()).Returns(existing);

        RuleUpsertRequest request = new(
            "Meetings Folder",
            "When user mentions any call or meeting",
            "Save notes under work/meetings/",
            "Move meetings under work/");

        Result<ActionProposal> proposed = await harness.Service.ProposeUpsertAsync(request);

        Assert.True(proposed.IsSuccess);
        Assert.Equal(ActionType.UpsertAdaptationRule, proposed.Value.ActionType);
        Assert.Equal(ActionProposalStatus.PendingApproval, proposed.Value.Status);
        Assert.NotNull(proposed.Value.DiffPreview);
        Assert.Contains("- Save notes under meetings/", proposed.Value.DiffPreview, StringComparison.Ordinal);
        Assert.Contains("+ Save notes under work/meetings/", proposed.Value.DiffPreview, StringComparison.Ordinal);

        await harness.ProfileRepository.DidNotReceive().SaveRuleWithVersionAsync(
            Arg.Any<AdaptationRule>(),
            Arg.Any<AdaptationRuleVersion>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ApplyApprovedUpsertAndRollback_ShouldVersionExportAndRestorePreviousVersion()
    {
        RuleTestHarness harness = new(FixedNow);
        Dictionary<Guid, AdaptationRule> rules = [];
        Dictionary<Guid, List<AdaptationRuleVersion>> versionsByRule = [];

        harness.ProfileRepository
            .SaveRuleWithVersionAsync(Arg.Any<AdaptationRule>(), Arg.Any<AdaptationRuleVersion>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                AdaptationRule r = call.Arg<AdaptationRule>();
                AdaptationRuleVersion v = call.Arg<AdaptationRuleVersion>();
                rules[r.Id] = r;
                if (!versionsByRule.TryGetValue(r.Id, out List<AdaptationRuleVersion>? list))
                {
                    list = [];
                    versionsByRule[r.Id] = list;
                }

                list.Add(v);
                return Result.Success();
            });

        harness.ProfileRepository.GetRuleByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => rules.GetValueOrDefault(call.Arg<Guid>()));
        harness.ProfileRepository.GetRuleByNameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => rules.Values.FirstOrDefault(r => string.Equals(r.Name, call.Arg<string>(), StringComparison.OrdinalIgnoreCase)));
        harness.ProfileRepository.GetRuleVersionsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => versionsByRule.TryGetValue(call.Arg<Guid>(), out List<AdaptationRuleVersion>? list) ? list : []);

        Result<AdaptationRule> v1Result = await harness.Service.ApplyApprovedUpsertAsync(new RuleUpsertRequest(
            "Morning Tone",
            "Before 10:00",
            "Keep tone ultra concise.",
            "Initial rule"));

        Assert.True(v1Result.IsSuccess);
        Assert.Equal(1, v1Result.Value.Version);

        Result<AdaptationRule> v2Result = await harness.Service.ApplyApprovedUpsertAsync(new RuleUpsertRequest(
            "Morning Tone",
            "Before 11:00",
            "Include motivational quotes.",
            "Try longer morning prompts",
            ExistingRuleId: v1Result.Value.Id));

        Assert.True(v2Result.IsSuccess);
        Assert.Equal(2, v2Result.Value.Version);
        Assert.Equal("Include motivational quotes.", v2Result.Value.Instructions);

        Result<AdaptationRule> rollbackResult = await harness.Service.RollbackToVersionAsync(v1Result.Value.Id, targetVersion: 1);

        Assert.True(rollbackResult.IsSuccess);
        Assert.Equal(3, rollbackResult.Value.Version);
        Assert.Equal("Keep tone ultra concise.", rollbackResult.Value.Instructions);
        Assert.Equal("Before 10:00", rollbackResult.Value.TriggerDescription);
        Assert.Equal(3, versionsByRule[v1Result.Value.Id].Count);

        await harness.Vault.Received(3).WriteSystemRuleExportAsync(
            Arg.Is<string>(f => f.StartsWith("morning-tone-", StringComparison.Ordinal) && f.EndsWith(".md", StringComparison.Ordinal)),
            Arg.Is<string>(md => md.Contains("## Wyzwalacz", StringComparison.Ordinal) && md.Contains("## Instrukcje", StringComparison.Ordinal)),
            Arg.Any<CancellationToken>());
        await harness.ProfileRepository.Received(1).AppendEventAsync(
            Arg.Is<BehavioralEvent>(e => e.EventType == BehavioralEventType.RuleRolledBack),
            Arg.Any<CancellationToken>());
    }

    private sealed class RuleTestHarness
    {
        public RuleTestHarness(DateTimeOffset now)
        {
            IClock clock = Substitute.For<IClock>();
            clock.UtcNow.Returns(now);

            ProfileRepository = Substitute.For<IUserProfileRepository>();
            ProfileRepository.GetAutonomyPolicyAsync(ActionType.UpsertAdaptationRule, Arg.Any<CancellationToken>())
                .Returns(AutonomyPolicy.CreateDefault(ActionType.UpsertAdaptationRule, now));
            ProfileRepository.AppendEventAsync(Arg.Any<BehavioralEvent>(), Arg.Any<CancellationToken>())
                .Returns(Result.Success());

            IActionProposalRepository proposalRepository = Substitute.For<IActionProposalRepository>();
            proposalRepository.AddAsync(Arg.Any<ActionProposal>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

            Vault = Substitute.For<IVaultFileSystem>();
            Vault.WriteSystemRuleExportAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(Result.Success());

            IRealtimeEventPublisher eventPublisher = Substitute.For<IRealtimeEventPublisher>();

            Service = new RuleManagementService(
                ProfileRepository,
                proposalRepository,
                Vault,
                eventPublisher,
                clock);
        }

        public IUserProfileRepository ProfileRepository { get; }
        public IVaultFileSystem Vault { get; }
        public RuleManagementService Service { get; }
    }
}
