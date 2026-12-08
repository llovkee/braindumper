using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Domain.Adaptation;

public enum CognitiveStateSource
{
    Inferred = 0,
    Explicit = 1
}

public sealed record CognitiveStateSnapshot
{
    private CognitiveStateSnapshot(
        EnergyLevel energyLevel,
        double overloadScore,
        FocusMode focusMode,
        DateTimeOffset updatedAt,
        CognitiveStateSource source)
    {
        EnergyLevel = energyLevel;
        OverloadScore = overloadScore;
        FocusMode = focusMode;
        UpdatedAt = updatedAt;
        Source = source;
    }

    public EnergyLevel EnergyLevel { get; }

    public double OverloadScore { get; }

    public FocusMode FocusMode { get; }

    public DateTimeOffset UpdatedAt { get; }

    public CognitiveStateSource Source { get; }

    public bool IsOverwhelmed => EnergyLevel == EnergyLevel.Overwhelmed || OverloadScore >= 0.75;

    public static CognitiveStateSnapshot Default(DateTimeOffset now) =>
        new(EnergyLevel.Medium, 0.2, FocusMode.Capture, now, CognitiveStateSource.Inferred);

    public static Result<CognitiveStateSnapshot> Create(
        EnergyLevel energyLevel,
        double overloadScore,
        FocusMode focusMode,
        DateTimeOffset updatedAt,
        CognitiveStateSource source)
    {
        if (double.IsNaN(overloadScore) || double.IsInfinity(overloadScore) || overloadScore is < 0.0 or > 1.0)
        {
            return Result<CognitiveStateSnapshot>.Failure(
                Error.Validation("cognitive_state.invalid_overload", "Wskaźnik przeciążenia musi mieścić się w zakresie 0.0-1.0."));
        }

        return Result<CognitiveStateSnapshot>.Success(
            new CognitiveStateSnapshot(energyLevel, overloadScore, focusMode, updatedAt, source));
    }
}
