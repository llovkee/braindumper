using Braindumper.Domain.Common;

namespace Braindumper.Domain.Thoughts;

public sealed record SpacedRepetitionState
{
    public const double DefaultEaseFactor = 2.5;
    public const double MinimumEaseFactor = 1.3;
    public const int MinimumQuality = 0;
    public const int MaximumQuality = 5;

    private SpacedRepetitionState(
        double easeFactor,
        int intervalDays,
        int repetitions,
        DateTimeOffset nextReviewAt,
        DateTimeOffset? lastReviewedAt)
    {
        EaseFactor = easeFactor;
        IntervalDays = intervalDays;
        Repetitions = repetitions;
        NextReviewAt = nextReviewAt;
        LastReviewedAt = lastReviewedAt;
    }

    public double EaseFactor { get; }

    public int IntervalDays { get; }

    public int Repetitions { get; }

    public DateTimeOffset NextReviewAt { get; }

    public DateTimeOffset? LastReviewedAt { get; }

    public static SpacedRepetitionState CreateInitial(DateTimeOffset now) =>
        new(
            easeFactor: DefaultEaseFactor,
            intervalDays: 1,
            repetitions: 0,
            nextReviewAt: now.AddDays(1),
            lastReviewedAt: null);

    public static Result<SpacedRepetitionState> Rehydrate(
        double easeFactor,
        int intervalDays,
        int repetitions,
        DateTimeOffset nextReviewAt,
        DateTimeOffset? lastReviewedAt)
    {
        if (double.IsNaN(easeFactor) || double.IsInfinity(easeFactor) || easeFactor < MinimumEaseFactor)
        {
            return Result<SpacedRepetitionState>.Failure(
                Error.Validation("sm2.invalid_ease_factor", $"Współczynnik łatwości musi wynosić co najmniej {MinimumEaseFactor}."));
        }

        if (intervalDays < 0)
        {
            return Result<SpacedRepetitionState>.Failure(
                Error.Validation("sm2.invalid_interval", "Interwał powtórki nie może być ujemny."));
        }

        if (repetitions < 0)
        {
            return Result<SpacedRepetitionState>.Failure(
                Error.Validation("sm2.invalid_repetitions", "Liczba powtórek nie może być ujemna."));
        }

        return Result<SpacedRepetitionState>.Success(
            new SpacedRepetitionState(easeFactor, intervalDays, repetitions, nextReviewAt, lastReviewedAt));
    }

    public Result<SpacedRepetitionState> ApplyReview(int quality, DateTimeOffset now)
    {
        if (quality is < MinimumQuality or > MaximumQuality)
        {
            return Result<SpacedRepetitionState>.Failure(
                Error.Validation("sm2.invalid_quality", $"Ocena powtórki musi mieścić się w zakresie {MinimumQuality}-{MaximumQuality}."));
        }

        double delta = 0.1 - ((5 - quality) * (0.08 + ((5 - quality) * 0.02)));
        double updatedEase = Math.Max(MinimumEaseFactor, Math.Round(EaseFactor + delta, 4, MidpointRounding.AwayFromZero));

        int updatedRepetitions;
        int updatedIntervalDays;

        if (quality < 3)
        {
            updatedRepetitions = 0;
            updatedIntervalDays = 1;
        }
        else
        {
            updatedRepetitions = Repetitions + 1;
            updatedIntervalDays = ComputeNextInterval(updatedRepetitions, updatedEase);
        }

        return Result<SpacedRepetitionState>.Success(new SpacedRepetitionState(
            easeFactor: updatedEase,
            intervalDays: updatedIntervalDays,
            repetitions: updatedRepetitions,
            nextReviewAt: now.AddDays(updatedIntervalDays),
            lastReviewedAt: now));
    }

    public bool IsDue(DateTimeOffset now) => NextReviewAt <= now;

    private int ComputeNextInterval(int updatedRepetitions, double updatedEase) =>
        updatedRepetitions switch
        {
            1 => 1,
            2 => 6,
            _ => Math.Max(1, (int)Math.Round(IntervalDays * updatedEase, MidpointRounding.AwayFromZero))
        };
}
