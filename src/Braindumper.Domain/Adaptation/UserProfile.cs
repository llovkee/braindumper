using Braindumper.Domain.Actions;

namespace Braindumper.Domain.Adaptation;

public sealed class UserProfile
{
    public UserProfile(
        IReadOnlyList<AdaptationRule> explicitRules,
        IReadOnlyList<BehavioralTrait> inferredTraits,
        CognitiveStateSnapshot currentState,
        IReadOnlyList<AutonomyPolicy> autonomyPolicies)
    {
        ArgumentNullException.ThrowIfNull(explicitRules);
        ArgumentNullException.ThrowIfNull(inferredTraits);
        ArgumentNullException.ThrowIfNull(currentState);
        ArgumentNullException.ThrowIfNull(autonomyPolicies);

        ExplicitRules = explicitRules;
        InferredTraits = inferredTraits;
        CurrentState = currentState;
        AutonomyPolicies = autonomyPolicies;
    }

    public IReadOnlyList<AdaptationRule> ExplicitRules { get; }

    public IReadOnlyList<BehavioralTrait> InferredTraits { get; }

    public CognitiveStateSnapshot CurrentState { get; }

    public IReadOnlyList<AutonomyPolicy> AutonomyPolicies { get; }

    public IReadOnlyList<AdaptationRule> GetActiveRules() =>
        ExplicitRules.Where(rule => rule.IsEnabled).ToList();

    public IReadOnlyList<BehavioralTrait> GetEffectiveTraits() =>
        InferredTraits.Where(trait => trait.OverrideState != TraitOverrideState.Dismissed).ToList();

    public AutonomyLevel GetAutonomyLevelFor(ActionType actionType)
    {
        AutonomyPolicy? policy = AutonomyPolicies.FirstOrDefault(p => p.ActionType == actionType);
        return policy?.Level ?? AutonomyLevel.RequireApproval;
    }
}
