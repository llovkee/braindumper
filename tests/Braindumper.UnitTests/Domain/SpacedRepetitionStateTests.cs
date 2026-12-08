using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.UnitTests.Domain;

public sealed class SpacedRepetitionStateTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateInitial_ShouldStartWithSm2Defaults()
    {
        SpacedRepetitionState state = SpacedRepetitionState.CreateInitial(BaseTime);

        Assert.Equal(2.5, state.EaseFactor);
        Assert.Equal(1, state.IntervalDays);
        Assert.Equal(0, state.Repetitions);
        Assert.Equal(BaseTime.AddDays(1), state.NextReviewAt);
        Assert.Null(state.LastReviewedAt);
        Assert.False(state.IsDue(BaseTime));
        Assert.True(state.IsDue(BaseTime.AddDays(1)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    public void ApplyReview_ShouldRejectOutOfRangeQuality(int invalidQuality)
    {
        SpacedRepetitionState initial = SpacedRepetitionState.CreateInitial(BaseTime);

        Result<SpacedRepetitionState> result = initial.ApplyReview(invalidQuality, BaseTime.AddDays(1));

        Assert.True(result.IsFailure);
        Assert.Equal("sm2.invalid_quality", result.Error.Code);
    }

    [Fact]
    public void ApplyReview_PerfectSequence_ShouldAdvanceIntervalsAndIncreaseEaseFactor()
    {
        SpacedRepetitionState state = SpacedRepetitionState.CreateInitial(BaseTime);

        DateTimeOffset day1 = BaseTime.AddDays(1);
        state = state.ApplyReview(5, day1).Value;
        Assert.Equal(1, state.Repetitions);
        Assert.Equal(1, state.IntervalDays);
        Assert.Equal(2.6, state.EaseFactor);
        Assert.Equal(day1.AddDays(1), state.NextReviewAt);

        DateTimeOffset day2 = day1.AddDays(1);
        state = state.ApplyReview(5, day2).Value;
        Assert.Equal(2, state.Repetitions);
        Assert.Equal(6, state.IntervalDays);
        Assert.Equal(2.7, state.EaseFactor);
        Assert.Equal(day2.AddDays(6), state.NextReviewAt);

        DateTimeOffset day8 = day2.AddDays(6);
        state = state.ApplyReview(5, day8).Value;
        Assert.Equal(3, state.Repetitions);
        Assert.Equal(2.8, state.EaseFactor);
        Assert.Equal(17, state.IntervalDays); // round(6 * 2.8 = 16.8) -> 17
        Assert.Equal(day8.AddDays(17), state.NextReviewAt);
    }

    [Fact]
    public void ApplyReview_LowQuality_ShouldResetRepetitionsAndRespectEaseFloor()
    {
        SpacedRepetitionState state = SpacedRepetitionState.CreateInitial(BaseTime);
        state = state.ApplyReview(4, BaseTime.AddDays(1)).Value;
        state = state.ApplyReview(4, BaseTime.AddDays(2)).Value;
        Assert.Equal(2, state.Repetitions);
        Assert.Equal(6, state.IntervalDays);

        DateTimeOffset reviewTime = BaseTime.AddDays(8);
        state = state.ApplyReview(2, reviewTime).Value;
        Assert.Equal(0, state.Repetitions);
        Assert.Equal(1, state.IntervalDays);
        Assert.Equal(reviewTime.AddDays(1), state.NextReviewAt);

        for (int i = 0; i < 6; i++)
        {
            state = state.ApplyReview(0, reviewTime.AddDays(i + 1)).Value;
        }

        Assert.Equal(SpacedRepetitionState.MinimumEaseFactor, state.EaseFactor);
    }

    [Fact]
    public void Rehydrate_ShouldRejectInvalidState()
    {
        Result<SpacedRepetitionState> lowEase = SpacedRepetitionState.Rehydrate(1.1, 1, 0, BaseTime, null);
        Result<SpacedRepetitionState> negativeInterval = SpacedRepetitionState.Rehydrate(2.5, -1, 0, BaseTime, null);
        Result<SpacedRepetitionState> negativeReps = SpacedRepetitionState.Rehydrate(2.5, 1, -2, BaseTime, null);

        Assert.True(lowEase.IsFailure);
        Assert.True(negativeInterval.IsFailure);
        Assert.True(negativeReps.IsFailure);
    }
}
