using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;

namespace Braindumper.Application.Abstractions;

public interface IUserProfileRepository
{
    Task<UserProfile> GetProfileAsync(CancellationToken cancellationToken = default);

    Task<CognitiveStateSnapshot> GetCurrentStateAsync(CancellationToken cancellationToken = default);

    Task<Result> SaveCurrentStateAsync(CognitiveStateSnapshot snapshot, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdaptationRule>> GetRulesAsync(CancellationToken cancellationToken = default);

    Task<AdaptationRule?> GetRuleByIdAsync(Guid ruleId, CancellationToken cancellationToken = default);

    Task<AdaptationRule?> GetRuleByNameAsync(string name, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdaptationRuleVersion>> GetRuleVersionsAsync(Guid ruleId, CancellationToken cancellationToken = default);

    Task<Result> SaveRuleWithVersionAsync(
        AdaptationRule rule,
        AdaptationRuleVersion version,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BehavioralTrait>> GetTraitsAsync(CancellationToken cancellationToken = default);

    Task<BehavioralTrait?> GetTraitByIdAsync(Guid traitId, CancellationToken cancellationToken = default);

    Task<BehavioralTrait?> GetTraitByKeyAsync(string key, CancellationToken cancellationToken = default);

    Task<Result> UpsertTraitAsync(BehavioralTrait trait, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AutonomyPolicy>> GetAutonomyPoliciesAsync(CancellationToken cancellationToken = default);

    Task<AutonomyPolicy> GetAutonomyPolicyAsync(ActionType actionType, CancellationToken cancellationToken = default);

    Task<Result> UpsertAutonomyPolicyAsync(AutonomyPolicy policy, CancellationToken cancellationToken = default);

    Task<Result> AppendEventAsync(BehavioralEvent behavioralEvent, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BehavioralEvent>> GetRecentEventsAsync(
        DateTimeOffset since,
        int limit = 500,
        CancellationToken cancellationToken = default);
}
