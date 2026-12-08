namespace Braindumper.Domain.Actions;

public sealed record AutonomyPolicy
{
    public const int UpgradeSuggestionApprovalThreshold = 5;

    private AutonomyPolicy(
        ActionType actionType,
        AutonomyLevel level,
        DateTimeOffset updatedAt,
        int approvalCount,
        int rejectionCount,
        bool suggestedUpgradeAvailable)
    {
        ActionType = actionType;
        Level = level;
        UpdatedAt = updatedAt;
        ApprovalCount = approvalCount;
        RejectionCount = rejectionCount;
        SuggestedUpgradeAvailable = suggestedUpgradeAvailable;
    }

    public ActionType ActionType { get; }

    public AutonomyLevel Level { get; }

    public DateTimeOffset UpdatedAt { get; }

    public int ApprovalCount { get; }

    public int RejectionCount { get; }

    public bool SuggestedUpgradeAvailable { get; }

    public static AutonomyPolicy CreateDefault(ActionType actionType, DateTimeOffset now) =>
        new(
            actionType: actionType,
            level: AutonomyLevel.RequireApproval,
            updatedAt: now,
            approvalCount: 0,
            rejectionCount: 0,
            suggestedUpgradeAvailable: false);

    public static AutonomyPolicy Rehydrate(
        ActionType actionType,
        AutonomyLevel level,
        DateTimeOffset updatedAt,
        int approvalCount,
        int rejectionCount,
        bool suggestedUpgradeAvailable) =>
        new(
            actionType,
            level,
            updatedAt,
            Math.Max(0, approvalCount),
            Math.Max(0, rejectionCount),
            suggestedUpgradeAvailable);

    public AutonomyPolicy WithLevel(AutonomyLevel newLevel, DateTimeOffset now) =>
        new(ActionType, newLevel, now, ApprovalCount, RejectionCount, suggestedUpgradeAvailable: false);

    public AutonomyPolicy RecordApproval(DateTimeOffset now)
    {
        int nextApprovals = ApprovalCount + 1;
        bool canSuggestUpgrade = Level == AutonomyLevel.RequireApproval
            && ActionType != ActionType.UpsertAdaptationRule
            && nextApprovals >= UpgradeSuggestionApprovalThreshold
            && RejectionCount == 0;

        return new AutonomyPolicy(ActionType, Level, now, nextApprovals, RejectionCount, canSuggestUpgrade);
    }

    public AutonomyPolicy RecordRejection(DateTimeOffset now) =>
        new(ActionType, Level, now, ApprovalCount, RejectionCount + 1, suggestedUpgradeAvailable: false);
}
