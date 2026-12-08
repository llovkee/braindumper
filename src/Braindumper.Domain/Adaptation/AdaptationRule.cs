using Braindumper.Domain.Common;

namespace Braindumper.Domain.Adaptation;

public sealed class AdaptationRule
{
    private AdaptationRule(
        Guid id,
        string name,
        string triggerDescription,
        string instructions,
        int version,
        bool isEnabled,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? approvedAt)
    {
        Id = id;
        Name = name;
        TriggerDescription = triggerDescription;
        Instructions = instructions;
        Version = version;
        IsEnabled = isEnabled;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        ApprovedAt = approvedAt;
    }

    public Guid Id { get; }

    public string Name { get; private set; }

    public string TriggerDescription { get; private set; }

    public string Instructions { get; private set; }

    public int Version { get; private set; }

    public bool IsEnabled { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    public static Result<AdaptationRule> Create(
        string name,
        string triggerDescription,
        string instructions,
        DateTimeOffset now,
        bool isEnabled = true,
        DateTimeOffset? approvedAt = null,
        Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(triggerDescription) || string.IsNullOrWhiteSpace(instructions))
        {
            return Result<AdaptationRule>.Failure(
                Error.Validation("adaptation_rule.empty_fields", "AdaptationRule requires non-empty name, triggerDescription, and instructions."));
        }

        return Result<AdaptationRule>.Success(new AdaptationRule(
            id ?? Guid.NewGuid(),
            name.Trim(),
            triggerDescription.Trim(),
            instructions.Trim(),
            version: 1,
            isEnabled: isEnabled,
            createdAt: now,
            updatedAt: now,
            approvedAt: approvedAt));
    }

    public static AdaptationRule Rehydrate(
        Guid id,
        string name,
        string triggerDescription,
        string instructions,
        int version,
        bool isEnabled,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? approvedAt) =>
        new(id, name, triggerDescription, instructions, version, isEnabled, createdAt, updatedAt, approvedAt);

    public Result<AdaptationRuleVersion> ApplyRevision(
        string name,
        string triggerDescription,
        string instructions,
        string changeSummary,
        DateTimeOffset now,
        bool approvedByUser)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(triggerDescription) || string.IsNullOrWhiteSpace(instructions))
        {
            return Result<AdaptationRuleVersion>.Failure(
                Error.Validation("adaptation_rule.empty_revision", "Rule revision requires non-empty name, triggerDescription, and instructions."));
        }

        Name = name.Trim();
        TriggerDescription = triggerDescription.Trim();
        Instructions = instructions.Trim();
        Version++;
        UpdatedAt = now;
        if (approvedByUser)
        {
            ApprovedAt = now;
        }

        return AdaptationRuleVersion.Create(
            Id,
            Version,
            Name,
            TriggerDescription,
            Instructions,
            changeSummary,
            now,
            approvedByUser);
    }

    public Result<AdaptationRuleVersion> RestoreFromVersion(AdaptationRuleVersion snapshot, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (snapshot.RuleId != Id)
        {
            return Result<AdaptationRuleVersion>.Failure(
                Error.Validation("adaptation_rule.version_mismatch", "Cannot restore rule from a version belonging to another rule."));
        }

        return ApplyRevision(
            snapshot.Name,
            snapshot.TriggerDescription,
            snapshot.Instructions,
            $"Rollback to version {snapshot.Version}",
            now,
            approvedByUser: true);
    }

    public void SetEnabled(bool enabled, DateTimeOffset now)
    {
        IsEnabled = enabled;
        UpdatedAt = now;
    }

    public AdaptationRuleVersion ToVersionSnapshot(string changeSummary, bool approvedByUser) =>
        AdaptationRuleVersion.Create(
            Id,
            Version,
            Name,
            TriggerDescription,
            Instructions,
            changeSummary,
            UpdatedAt,
            approvedByUser).Value;
}
