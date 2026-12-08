using Braindumper.Domain.Common;

namespace Braindumper.Domain.Adaptation;

public sealed record AdaptationRuleVersion
{
    private AdaptationRuleVersion(
        Guid id,
        Guid ruleId,
        int version,
        string name,
        string triggerDescription,
        string instructions,
        string changeSummary,
        DateTimeOffset createdAt,
        bool approvedByUser)
    {
        Id = id;
        RuleId = ruleId;
        Version = version;
        Name = name;
        TriggerDescription = triggerDescription;
        Instructions = instructions;
        ChangeSummary = changeSummary;
        CreatedAt = createdAt;
        ApprovedByUser = approvedByUser;
    }

    public Guid Id { get; }

    public Guid RuleId { get; }

    public int Version { get; }

    public string Name { get; }

    public string TriggerDescription { get; }

    public string Instructions { get; }

    public string ChangeSummary { get; }

    public DateTimeOffset CreatedAt { get; }

    public bool ApprovedByUser { get; }

    public static Result<AdaptationRuleVersion> Create(
        Guid ruleId,
        int version,
        string name,
        string triggerDescription,
        string instructions,
        string changeSummary,
        DateTimeOffset createdAt,
        bool approvedByUser,
        Guid? id = null)
    {
        if (ruleId == Guid.Empty || version < 1)
        {
            return Result<AdaptationRuleVersion>.Failure(
                Error.Validation("rule_version.invalid_identity", "Rule version requires a valid ruleId and version >= 1."));
        }

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(triggerDescription) || string.IsNullOrWhiteSpace(instructions))
        {
            return Result<AdaptationRuleVersion>.Failure(
                Error.Validation("rule_version.empty_fields", "Rule version requires name, triggerDescription, and instructions."));
        }

        return Result<AdaptationRuleVersion>.Success(new AdaptationRuleVersion(
            id ?? Guid.NewGuid(),
            ruleId,
            version,
            name.Trim(),
            triggerDescription.Trim(),
            instructions.Trim(),
            string.IsNullOrWhiteSpace(changeSummary) ? $"Version {version}" : changeSummary.Trim(),
            createdAt,
            approvedByUser));
    }
}
