using Braindumper.Domain.Common;

namespace Braindumper.Domain.Adaptation;

public sealed class BehavioralTrait
{
    private BehavioralTrait(
        Guid id,
        string key,
        string value,
        double confidence,
        string evidenceSummary,
        TraitOverrideState overrideState,
        DateTimeOffset updatedAt)
    {
        Id = id;
        Key = key;
        Value = value;
        Confidence = confidence;
        EvidenceSummary = evidenceSummary;
        OverrideState = overrideState;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; }

    public string Key { get; }

    public string Value { get; private set; }

    public double Confidence { get; private set; }

    public string EvidenceSummary { get; private set; }

    public TraitOverrideState OverrideState { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<BehavioralTrait> Create(
        string key,
        string value,
        double confidence,
        string evidenceSummary,
        DateTimeOffset updatedAt,
        TraitOverrideState overrideState = TraitOverrideState.Active,
        Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(value))
        {
            return Result<BehavioralTrait>.Failure(
                Error.Validation("behavioral_trait.invalid_key_value", "BehavioralTrait requires non-empty key and value."));
        }

        if (double.IsNaN(confidence) || double.IsInfinity(confidence) || confidence is < 0.0 or > 1.0)
        {
            return Result<BehavioralTrait>.Failure(
                Error.Validation("behavioral_trait.invalid_confidence", "Trait confidence must be between 0.0 and 1.0."));
        }

        return Result<BehavioralTrait>.Success(new BehavioralTrait(
            id ?? Guid.NewGuid(),
            key.Trim(),
            value.Trim(),
            confidence,
            string.IsNullOrWhiteSpace(evidenceSummary) ? "Inferred locally from recent interactions." : evidenceSummary.Trim(),
            overrideState,
            updatedAt));
    }

    public static BehavioralTrait Rehydrate(
        Guid id,
        string key,
        string value,
        double confidence,
        string evidenceSummary,
        TraitOverrideState overrideState,
        DateTimeOffset updatedAt) =>
        new(id, key, value, confidence, evidenceSummary, overrideState, updatedAt);

    public Result ApplyUserOverride(TraitOverrideState overrideState, string? customValue, DateTimeOffset now)
    {
        OverrideState = overrideState;
        if (!string.IsNullOrWhiteSpace(customValue))
        {
            Value = customValue.Trim();
            Confidence = 1.0;
        }

        UpdatedAt = now;
        return Result.Success();
    }

    public Result RefreshInference(string value, double confidence, string evidenceSummary, DateTimeOffset now)
    {
        if (OverrideState is TraitOverrideState.Pinned or TraitOverrideState.Dismissed)
        {
            return Result.Success();
        }

        if (string.IsNullOrWhiteSpace(value) || double.IsNaN(confidence) || confidence is < 0.0 or > 1.0)
        {
            return Result.Failure(
                Error.Validation("behavioral_trait.invalid_refresh", "Invalid inferred trait value or confidence."));
        }

        Value = value.Trim();
        Confidence = confidence;
        EvidenceSummary = string.IsNullOrWhiteSpace(evidenceSummary) ? EvidenceSummary : evidenceSummary.Trim();
        UpdatedAt = now;
        return Result.Success();
    }
}
