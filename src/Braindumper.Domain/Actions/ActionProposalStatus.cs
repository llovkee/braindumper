namespace Braindumper.Domain.Actions;

public enum ActionProposalStatus
{
    PendingApproval = 0,
    Approved = 1,
    Executed = 2,
    Rejected = 3,
    Failed = 4,
    RolledBack = 5
}
