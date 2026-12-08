using Braindumper.Application.Abstractions;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;

namespace Braindumper.Infrastructure.Persistence;

public sealed class SqliteUserProfileRepository : IUserProfileRepository
{
    private readonly AdaptationRuleStore _ruleStore;
    private readonly SqliteBehavioralStore _behavioralStore;
    private readonly AutonomyPolicyStore _autonomyPolicyStore;

    public SqliteUserProfileRepository(
        SqliteConnectionFactory connectionFactory,
        IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        _ruleStore = new AdaptationRuleStore(connectionFactory);
        _behavioralStore = new SqliteBehavioralStore(connectionFactory, clock);
        _autonomyPolicyStore = new AutonomyPolicyStore(connectionFactory, clock);
    }

    public async Task<UserProfile> GetProfileAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<AdaptationRule> rules = await _ruleStore.GetRulesAsync(cancellationToken);
        IReadOnlyList<BehavioralTrait> traits = await _behavioralStore.GetTraitsAsync(cancellationToken);
        CognitiveStateSnapshot state = await _behavioralStore.GetCurrentStateAsync(cancellationToken);
        IReadOnlyList<AutonomyPolicy> policies = await _autonomyPolicyStore.GetAllAsync(cancellationToken);

        return new UserProfile(rules, traits, state, policies);
    }

    public Task<CognitiveStateSnapshot> GetCurrentStateAsync(CancellationToken cancellationToken = default) =>
        _behavioralStore.GetCurrentStateAsync(cancellationToken);

    public Task<Result> SaveCurrentStateAsync(
        CognitiveStateSnapshot snapshot,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return _behavioralStore.SaveCurrentStateAsync(snapshot, cancellationToken);
    }

    public Task<IReadOnlyList<AdaptationRule>> GetRulesAsync(CancellationToken cancellationToken = default) =>
        _ruleStore.GetRulesAsync(cancellationToken);

    public Task<AdaptationRule?> GetRuleByIdAsync(Guid ruleId, CancellationToken cancellationToken = default) =>
        _ruleStore.GetRuleByIdAsync(ruleId, cancellationToken);

    public Task<AdaptationRule?> GetRuleByNameAsync(string name, CancellationToken cancellationToken = default) =>
        _ruleStore.GetRuleByNameAsync(name, cancellationToken);

    public Task<IReadOnlyList<AdaptationRuleVersion>> GetRuleVersionsAsync(
        Guid ruleId,
        CancellationToken cancellationToken = default) =>
        _ruleStore.GetRuleVersionsAsync(ruleId, cancellationToken);

    public Task<Result> SaveRuleWithVersionAsync(
        AdaptationRule rule,
        AdaptationRuleVersion version,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(version);
        return _ruleStore.SaveRuleWithVersionAsync(rule, version, cancellationToken);
    }

    public Task<IReadOnlyList<BehavioralTrait>> GetTraitsAsync(CancellationToken cancellationToken = default) =>
        _behavioralStore.GetTraitsAsync(cancellationToken);

    public Task<BehavioralTrait?> GetTraitByIdAsync(Guid traitId, CancellationToken cancellationToken = default) =>
        _behavioralStore.GetTraitByIdAsync(traitId, cancellationToken);

    public Task<BehavioralTrait?> GetTraitByKeyAsync(string key, CancellationToken cancellationToken = default) =>
        _behavioralStore.GetTraitByKeyAsync(key, cancellationToken);

    public Task<Result> UpsertTraitAsync(BehavioralTrait trait, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trait);
        return _behavioralStore.UpsertTraitAsync(trait, cancellationToken);
    }

    public Task<IReadOnlyList<AutonomyPolicy>> GetAutonomyPoliciesAsync(CancellationToken cancellationToken = default) =>
        _autonomyPolicyStore.GetAllAsync(cancellationToken);

    public Task<AutonomyPolicy> GetAutonomyPolicyAsync(
        ActionType actionType,
        CancellationToken cancellationToken = default) =>
        _autonomyPolicyStore.GetAsync(actionType, cancellationToken);

    public Task<Result> UpsertAutonomyPolicyAsync(
        AutonomyPolicy policy,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return _autonomyPolicyStore.UpsertAsync(policy, cancellationToken);
    }

    public Task<Result> AppendEventAsync(
        BehavioralEvent behavioralEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(behavioralEvent);
        return _behavioralStore.AppendEventAsync(behavioralEvent, cancellationToken);
    }

    public Task<IReadOnlyList<BehavioralEvent>> GetRecentEventsAsync(
        DateTimeOffset since,
        int limit = 500,
        CancellationToken cancellationToken = default) =>
        _behavioralStore.GetRecentEventsAsync(since, limit, cancellationToken);
}
