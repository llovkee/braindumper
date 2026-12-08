using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Actions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using NSubstitute;

namespace Braindumper.UnitTests.Application;

public sealed class AutonomyPolicyEngineTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProposeAsync_WhenRequireApproval_ShouldBlockExecutionAndPublishActionProposed()
    {
        AutonomyTestHarness harness = new(FixedNow);
        harness.ProfileRepository
            .GetAutonomyPolicyAsync(ActionType.CreateCalendarEvent, Arg.Any<CancellationToken>())
            .Returns(AutonomyPolicy.CreateDefault(ActionType.CreateCalendarEvent, FixedNow));

        Result<ActionProposal> result = await harness.Engine.ProposeAsync(
            ActionType.CreateCalendarEvent,
            "{\"title\":\"Dentysta\",\"startUtc\":\"2026-12-09T14:00:00Z\"}",
            "Dodaj wizyte: Dentysta",
            "Wykryto termin wizyty.");

        Assert.True(result.IsSuccess);
        Assert.Equal(ActionProposalStatus.PendingApproval, result.Value.Status);
        await harness.CalendarPlugin.DidNotReceive().ExecuteAsync(Arg.Any<ActionProposal>(), Arg.Any<CancellationToken>());
        await harness.ProposalRepository.Received(1).AddAsync(result.Value, Arg.Any<CancellationToken>());
        await harness.EventPublisher.Received(1).PublishAsync(
            Arg.Is<RealtimeEvent>(e => e.EventType == SseEventTypes.ActionProposed),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProposeAsync_WhenAuto_ShouldExecutePluginImmediatelyAndPersistAudit()
    {
        AutonomyTestHarness harness = new(FixedNow);
        AutonomyPolicy autoPolicy = AutonomyPolicy.CreateDefault(ActionType.CreateCalendarEvent, FixedNow)
            .WithLevel(AutonomyLevel.Auto, FixedNow);
        harness.ProfileRepository
            .GetAutonomyPolicyAsync(ActionType.CreateCalendarEvent, Arg.Any<CancellationToken>())
            .Returns(autoPolicy);

        Result<ActionProposal> result = await harness.Engine.ProposeAsync(
            ActionType.CreateCalendarEvent,
            "{\"title\":\"Standup\",\"startUtc\":\"2026-12-09T09:00:00Z\"}",
            "Dodaj Standup",
            "Cykliczne spotkanie.");

        Assert.True(result.IsSuccess);
        Assert.Equal(ActionProposalStatus.Executed, result.Value.Status);
        Assert.Contains("event.ics", result.Value.ExecutionResultJson, StringComparison.Ordinal);
        await harness.CalendarPlugin.Received(1).ExecuteAsync(result.Value, Arg.Any<CancellationToken>());
        await harness.ProposalRepository.Received(1).UpdateAsync(result.Value, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ApproveAndExecuteAsync_ForUpsertAdaptationRule_ShouldApplyThroughRuleManagementService()
    {
        AutonomyTestHarness harness = new(FixedNow);
        RuleUpsertRequest ruleRequest = new(
            "Spotkania",
            "Gdy notatka dotyczy spotkania",
            "Zapisuj w folderze spotkania/",
            "Nowa regula");

        ActionProposal pending = ActionProposal.Create(
            ActionType.UpsertAdaptationRule,
            AutonomyLevel.RequireApproval,
            JsonSerializer.Serialize(ruleRequest),
            "Create adaptation rule: Spotkania",
            "Propozycja z MetaRule",
            FixedNow).Value;

        harness.ProposalRepository.GetByIdAsync(pending.Id, Arg.Any<CancellationToken>()).Returns(pending);
        harness.ProfileRepository
            .GetAutonomyPolicyAsync(ActionType.UpsertAdaptationRule, Arg.Any<CancellationToken>())
            .Returns(AutonomyPolicy.CreateDefault(ActionType.UpsertAdaptationRule, FixedNow));

        AdaptationRule appliedRule = AdaptationRule.Create(
            ruleRequest.Name,
            ruleRequest.TriggerDescription,
            ruleRequest.Instructions,
            FixedNow,
            approvedAt: FixedNow).Value;

        harness.RuleManagementService
            .ApplyApprovedUpsertAsync(Arg.Is<RuleUpsertRequest>(r => r.Name == "Spotkania"), Arg.Any<CancellationToken>())
            .Returns(Result<AdaptationRule>.Success(appliedRule));

        Result<ActionProposal> result = await harness.Engine.ApproveAndExecuteAsync(pending.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(ActionProposalStatus.Executed, result.Value.Status);
        await harness.RuleManagementService.Received(1).ApplyApprovedUpsertAsync(
            Arg.Is<RuleUpsertRequest>(r => r.Name == "Spotkania"),
            Arg.Any<CancellationToken>());
        await harness.ProfileRepository.Received(1).UpsertAutonomyPolicyAsync(
            Arg.Is<AutonomyPolicy>(p => p.ApprovalCount == 1),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectAsync_ShouldMarkRejectedAndNeverExecutePlugin()
    {
        AutonomyTestHarness harness = new(FixedNow);
        ActionProposal pending = ActionProposal.Create(
            ActionType.CreateCalendarEvent,
            AutonomyLevel.RequireApproval,
            "{\"title\":\"Test\"}",
            "Dodaj Test",
            "Test reason",
            FixedNow).Value;

        harness.ProposalRepository.GetByIdAsync(pending.Id, Arg.Any<CancellationToken>()).Returns(pending);
        harness.ProfileRepository
            .GetAutonomyPolicyAsync(ActionType.CreateCalendarEvent, Arg.Any<CancellationToken>())
            .Returns(AutonomyPolicy.CreateDefault(ActionType.CreateCalendarEvent, FixedNow));

        Result<ActionProposal> rejected = await harness.Engine.RejectAsync(pending.Id, "Nieaktualne");

        Assert.True(rejected.IsSuccess);
        Assert.Equal(ActionProposalStatus.Rejected, rejected.Value.Status);
        Assert.Equal("Nieaktualne", rejected.Value.ErrorMessage);
        await harness.CalendarPlugin.DidNotReceive().ExecuteAsync(Arg.Any<ActionProposal>(), Arg.Any<CancellationToken>());
        await harness.ProfileRepository.Received(1).UpsertAutonomyPolicyAsync(
            Arg.Is<AutonomyPolicy>(p => p.RejectionCount == 1),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdatePolicyLevelAsync_ForUpsertAdaptationRuleToAuto_ShouldReturnForbidden()
    {
        AutonomyTestHarness harness = new(FixedNow);

        Result<AutonomyPolicy> result = await harness.Engine.UpdatePolicyLevelAsync(
            ActionType.UpsertAdaptationRule,
            AutonomyLevel.Auto);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
    }

    private sealed class AutonomyTestHarness
    {
        public AutonomyTestHarness(DateTimeOffset now)
        {
            Clock = Substitute.For<IClock>();
            Clock.UtcNow.Returns(now);

            ProfileRepository = Substitute.For<IUserProfileRepository>();
            ProfileRepository.UpsertAutonomyPolicyAsync(Arg.Any<AutonomyPolicy>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
            ProfileRepository.AppendEventAsync(Arg.Any<BehavioralEvent>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

            ProposalRepository = Substitute.For<IActionProposalRepository>();
            ProposalRepository.AddAsync(Arg.Any<ActionProposal>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
            ProposalRepository.UpdateAsync(Arg.Any<ActionProposal>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

            RuleManagementService = Substitute.For<IRuleManagementService>();
            EventPublisher = Substitute.For<IRealtimeEventPublisher>();

            CalendarPlugin = Substitute.For<IActionPlugin>();
            CalendarPlugin.ActionType.Returns(ActionType.CreateCalendarEvent);
            CalendarPlugin.ValidateAsync(Arg.Any<ActionProposal>(), Arg.Any<CancellationToken>())
                .Returns(ActionValidationResult.Valid());
            CalendarPlugin.ExecuteAsync(Arg.Any<ActionProposal>(), Arg.Any<CancellationToken>())
                .Returns(Result<ActionExecutionResult>.Success(new ActionExecutionResult(true, "Saved .ics", "{\"ics\":\"event.ics\"}")));

            IActionPluginRegistry registry = Substitute.For<IActionPluginRegistry>();
            registry.GetPlugin(ActionType.CreateCalendarEvent).Returns(CalendarPlugin);

            ActionExecutionService executionService = new(
                registry,
                ProposalRepository,
                RuleManagementService,
                ProfileRepository,
                EventPublisher,
                Clock);

            Engine = new AutonomyPolicyEngine(
                ProfileRepository,
                ProposalRepository,
                executionService,
                EventPublisher,
                Clock);
        }

        public IClock Clock { get; }
        public IUserProfileRepository ProfileRepository { get; }
        public IActionProposalRepository ProposalRepository { get; }
        public IRuleManagementService RuleManagementService { get; }
        public IRealtimeEventPublisher EventPublisher { get; }
        public IActionPlugin CalendarPlugin { get; }
        public AutonomyPolicyEngine Engine { get; }
    }
}
