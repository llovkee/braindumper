using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Application.Surfacing;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Braindumper.UnitTests.Application;

public sealed class SurfacingEngineTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 8, 11, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task BuildSurfacePlan_WhenHighEnergy_ShouldReturnThreeToFiveEnergyMatchedItems()
    {
        List<ThoughtAtom> atoms =
        [
            CreateTask("Architektura modulu X", EnergyLevel.High, ActivationFriction.Medium, UrgencyLevel.Soon),
            CreateTask("Refaktoryzacja bazy", EnergyLevel.High, ActivationFriction.Low, UrgencyLevel.None),
            CreateTask("Przeglad PR", EnergyLevel.Medium, ActivationFriction.Low, UrgencyLevel.Soon),
            CreateTask("Odpisac na maila", EnergyLevel.Low, ActivationFriction.Low, UrgencyLevel.None),
            CreateTask("Kupic kabelek", EnergyLevel.Low, ActivationFriction.Low, UrgencyLevel.None),
            CreateTask("Dodatkowe zadanie 6", EnergyLevel.Low, ActivationFriction.Medium, UrgencyLevel.None)
        ];

        SurfacingEngine engine = CreateEngine(
            CognitiveStateSnapshot.Create(EnergyLevel.High, 0.15, FocusMode.DeepWork, FixedNow, CognitiveStateSource.Explicit).Value,
            atoms,
            dueReviews: []);

        SurfacingPlan plan = await engine.BuildSurfacePlanAsync();

        Assert.Equal(EnergyLevel.High, plan.EffectiveEnergy);
        Assert.Equal(FocusMode.DeepWork, plan.FocusMode);
        Assert.InRange(plan.FocusItems.Count, 3, 5);
        Assert.Equal("Architektura modulu X", plan.FocusItems[0].Atom.Title);
    }

    [Fact]
    public async Task BuildSurfacePlan_WhenOverwhelmed_ShouldReturnOnlyOneToTwoSimplestLowestFrictionMicroSteps()
    {
        ThoughtAtom heavyWall = CreateTask(
            "Rozliczenie roczne",
            EnergyLevel.High,
            ActivationFriction.High,
            UrgencyLevel.Deadline,
            microStep: null);
        ThoughtAtom simpleMicro1 = CreateTask(
            "Faktura VAT",
            EnergyLevel.Low,
            ActivationFriction.Low,
            UrgencyLevel.Soon,
            microStep: "Otworz szablon faktury i wpisz dzisiejsza date.");
        ThoughtAtom simpleMicro2 = CreateTask(
            "Odpisac Ani",
            EnergyLevel.Low,
            ActivationFriction.Low,
            UrgencyLevel.None,
            microStep: "Napisz jedno zdanie: odezwe sie jutro.");
        ThoughtAtom mediumMicro = CreateTask(
            "Posprzatac biurko",
            EnergyLevel.Medium,
            ActivationFriction.Medium,
            UrgencyLevel.None,
            microStep: "Odloz kubki do kuchni.");

        ThoughtAtom dueKnowledge = CreateKnowledge("SM-2 card", FixedNow.AddHours(-2), easeFactor: 2.0);

        SurfacingEngine engine = CreateEngine(
            CognitiveStateSnapshot.Create(EnergyLevel.Overwhelmed, 0.9, FocusMode.Recovery, FixedNow, CognitiveStateSource.Explicit).Value,
            [heavyWall, mediumMicro, simpleMicro1, simpleMicro2],
            dueReviews: [dueKnowledge]);

        SurfacingPlan plan = await engine.BuildSurfacePlanAsync(maxItems: 5);

        Assert.Equal(EnergyLevel.Overwhelmed, plan.EffectiveEnergy);
        Assert.Equal(FocusMode.Recovery, plan.FocusMode);
        Assert.InRange(plan.FocusItems.Count, 1, 2);
        Assert.All(plan.FocusItems, item => Assert.True(item.ShowMicroStepOnly));
        Assert.DoesNotContain(plan.FocusItems, item => item.Atom.Id == heavyWall.Id);
        Assert.All(plan.FocusItems, item => Assert.Equal(ActivationFriction.Low, item.Atom.Metadata.ActivationFriction));
        Assert.Empty(plan.DueReviews);
    }

    [Fact]
    public async Task BuildSurfacePlan_WhenDeferCountAtLeastThree_ShouldIncludeGuiltFreeSuggestionAndNoPunitiveLanguage()
    {
        ThoughtAtom avoided = CreateTask(
            "Porzadek w dokumentach",
            EnergyLevel.Medium,
            ActivationFriction.Medium,
            UrgencyLevel.Deadline,
            dueAt: FixedNow.AddDays(-2));
        avoided.Defer(FixedNow.AddDays(-3));
        avoided.Defer(FixedNow.AddDays(-2));
        avoided.Defer(FixedNow.AddDays(-1));

        SurfacingEngine engine = CreateEngine(
            CognitiveStateSnapshot.Default(FixedNow),
            [avoided],
            dueReviews: []);

        SurfacingPlan plan = await engine.BuildSurfacePlanAsync();

        SurfacedItem item = Assert.Single(plan.FocusItems);
        Assert.True(item.SuggestGuiltFreeRelease);
        Assert.Contains("2-min", item.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("odpuść bez winy", item.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("zaleg", item.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("overdue", item.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildSurfacePlan_ShouldPrioritizeDueSm2KnowledgeReviewsSeparatelyFromFocusItems()
    {
        ThoughtAtom oldestDue = CreateKnowledge("Najstarsza powtorka", FixedNow.AddDays(-3), easeFactor: 2.3);
        ThoughtAtom harderSameTime = CreateKnowledge("Trudniejsza powtorka", FixedNow.AddHours(-5), easeFactor: 1.5);
        ThoughtAtom easierSameTime = CreateKnowledge("Latwiejsza powtorka", FixedNow.AddHours(-5), easeFactor: 2.5);
        ThoughtAtom futureNotDue = CreateKnowledge("Przyszla powtorka", FixedNow.AddDays(2), easeFactor: 2.5);
        ThoughtAtom regularTask = CreateTask("Zwykle zadanie", EnergyLevel.Medium, ActivationFriction.Low, UrgencyLevel.None);

        SurfacingEngine engine = CreateEngine(
            CognitiveStateSnapshot.Default(FixedNow),
            [regularTask, oldestDue],
            dueReviews: [easierSameTime, futureNotDue, oldestDue, harderSameTime],
            maxDueReviews: 3);

        SurfacingPlan plan = await engine.BuildSurfacePlanAsync();

        Assert.Single(plan.FocusItems);
        Assert.Equal(regularTask.Id, plan.FocusItems[0].Atom.Id);

        Assert.Equal(3, plan.DueReviews.Count);
        Assert.Equal(oldestDue.Id, plan.DueReviews[0].Id);
        Assert.Equal(harderSameTime.Id, plan.DueReviews[1].Id);
        Assert.Equal(easierSameTime.Id, plan.DueReviews[2].Id);
    }

    private static SurfacingEngine CreateEngine(
        CognitiveStateSnapshot state,
        IReadOnlyList<ThoughtAtom> atoms,
        IReadOnlyList<ThoughtAtom> dueReviews,
        int maxDueReviews = 3)
    {
        IThoughtAtomRepository atomRepository = Substitute.For<IThoughtAtomRepository>();
        atomRepository
            .GetByLifecycleStatesAsync(Arg.Any<IReadOnlyCollection<AtomLifecycleState>>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(atoms);
        atomRepository
            .GetDueForReviewAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(dueReviews);

        IUserProfileRepository profileRepository = Substitute.For<IUserProfileRepository>();
        profileRepository.GetCurrentStateAsync(Arg.Any<CancellationToken>()).Returns(state);

        IClock clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(FixedNow);

        return new SurfacingEngine(
            atomRepository,
            profileRepository,
            clock,
            Options.Create(new SurfacingOptions { DefaultMaxItems = 5, OverwhelmedMaxItems = 2, MaxDueReviews = maxDueReviews }));
    }

    private static ThoughtAtom CreateTask(
        string title,
        EnergyLevel requiredEnergy,
        ActivationFriction friction,
        UrgencyLevel urgency,
        string? microStep = null,
        DateTimeOffset? dueAt = null)
    {
        CognitiveMetadata meta = CognitiveMetadata.Create(
            emotionalValence: 0.0,
            arousal: 0.4,
            activationFriction: friction,
            requiredEnergy: requiredEnergy,
            urgency: urgency,
            dueAt: dueAt,
            microStep: microStep).Value;

        return ThoughtAtom.Create(Guid.NewGuid(), AtomKind.Task, title, title, meta, FixedNow).Value;
    }

    private static ThoughtAtom CreateKnowledge(string title, DateTimeOffset nextReviewAt, double easeFactor)
    {
        SpacedRepetitionState sm2 = SpacedRepetitionState.Rehydrate(easeFactor, 1, 1, nextReviewAt, FixedNow.AddDays(-1)).Value;
        return ThoughtAtom.Create(
            Guid.NewGuid(),
            AtomKind.Knowledge,
            title,
            $"Notatka: {title}",
            CognitiveMetadata.Neutral,
            FixedNow.AddDays(-5),
            spacedRepetition: sm2).Value;
    }
}
