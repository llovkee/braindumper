using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;

namespace Braindumper.UnitTests.Domain;

public sealed class AdaptationAndActionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AutonomyPolicy_ShouldDefaultToRequireApprovalForAllActionTypes()
    {
        foreach (ActionType actionType in Enum.GetValues<ActionType>())
        {
            AutonomyPolicy policy = AutonomyPolicy.CreateDefault(actionType, Now);
            Assert.Equal(AutonomyLevel.RequireApproval, policy.Level);
        }
    }

    [Fact]
    public void ActionProposal_ShouldEnforceApprovalBeforeExecutionAndAllowRollback()
    {
        Result<ActionProposal> created = ActionProposal.Create(
            ActionType.CreateCalendarEvent,
            AutonomyLevel.RequireApproval,
            "{\"title\":\"Dentysta\"}",
            "Dodaj wydarzenie: Dentysta",
            "Wykryto termin wizyty.",
            Now);

        Assert.True(created.IsSuccess);
        ActionProposal proposal = created.Value;
        Assert.Equal(ActionProposalStatus.PendingApproval, proposal.Status);

        Assert.True(proposal.MarkExecuted("{}", Now).IsFailure);
        Assert.True(proposal.Approve(Now.AddMinutes(1)).IsSuccess);
        Assert.True(proposal.MarkExecuted("{\"ics\":\"event.ics\"}", Now.AddMinutes(2)).IsSuccess);
        Assert.Equal(ActionProposalStatus.Executed, proposal.Status);
        Assert.True(proposal.MarkRolledBack(Now.AddMinutes(3)).IsSuccess);
        Assert.Equal(ActionProposalStatus.RolledBack, proposal.Status);
    }

    [Fact]
    public void AdaptationRule_ShouldSupportVersioningAndRollback()
    {
        AdaptationRule rule = AdaptationRule.Create(
            "Meetings Folder",
            "When user mentions a meeting",
            "Save notes under meetings/",
            Now,
            approvedAt: Now).Value;

        AdaptationRuleVersion v1 = rule.ToVersionSnapshot("Initial version", approvedByUser: true);
        AdaptationRuleVersion v2 = rule.ApplyRevision(
            "Meetings Folder",
            "When user mentions any call or meeting",
            "Save notes under work/meetings/",
            "Move to work/meetings",
            Now.AddDays(1),
            approvedByUser: true).Value;

        Assert.Equal(2, rule.Version);
        Assert.Equal(2, v2.Version);

        Result<AdaptationRuleVersion> rollbackResult = rule.RestoreFromVersion(v1, Now.AddDays(2));
        Assert.True(rollbackResult.IsSuccess);
        Assert.Equal(3, rule.Version);
        Assert.Equal("Save notes under meetings/", rule.Instructions);
    }

    [Fact]
    public void BehavioralTrait_ShouldRespectPinnedAndDismissedUserOverrides()
    {
        BehavioralTrait trait = BehavioralTrait.Create(
            "PeakFocusHours",
            "09:00-12:00",
            0.8,
            "Based on 12 completed tasks.",
            Now).Value;

        trait.ApplyUserOverride(TraitOverrideState.Pinned, "10:00-13:00", Now.AddHours(1));
        trait.RefreshInference("20:00-22:00", 0.9, "New inference", Now.AddHours(2));

        Assert.Equal("10:00-13:00", trait.Value);
        Assert.Equal(1.0, trait.Confidence);
        Assert.Equal(TraitOverrideState.Pinned, trait.OverrideState);
    }
}
