namespace Braindumper.Domain.Adaptation;

public enum BehavioralEventType
{
    DumpCaptured = 0,
    AtomCompleted = 1,
    AtomDeferred = 2,
    AtomArchived = 3,
    AtomReviewed = 4,
    ActionApproved = 5,
    ActionRejected = 6,
    StateReported = 7,
    TraitOverridden = 8,
    RuleRolledBack = 9
}
