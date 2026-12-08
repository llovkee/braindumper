using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.UnitTests.Domain;

public sealed class ThoughtAtomTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_KnowledgeAtom_ShouldInitializeSpacedRepetition()
    {
        CognitiveMetadata metadata = CognitiveMetadata.Create(
            emotionalValence: 0.2,
            arousal: 0.4,
            activationFriction: ActivationFriction.Low,
            requiredEnergy: EnergyLevel.Medium,
            mnemonicCue: "Przychod = caly tort, Dochod = tort po odjeciu kosztow.").Value;

        Result<ThoughtAtom> result = ThoughtAtom.Create(
            Guid.NewGuid(),
            AtomKind.Knowledge,
            "Przychod vs dochod",
            "Przychod to laczna wartosc sprzedazy; dochod to przychod pomniejszony o koszty.",
            metadata,
            Now,
            tags: ["Finanse", "finanse", "  Podstawy "]);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value.SpacedRepetition);
        Assert.Equal(["finanse", "podstawy"], result.Value.Tags);
        Assert.Equal("Przychod = caly tort, Dochod = tort po odjeciu kosztow.", result.Value.Metadata.MnemonicCue);
    }

    [Fact]
    public void Create_ShouldRejectInvalidInputs()
    {
        Result<ThoughtAtom> emptyDump = ThoughtAtom.Create(Guid.Empty, AtomKind.Task, "T", "C", CognitiveMetadata.Neutral, Now);
        Result<ThoughtAtom> emptyTitle = ThoughtAtom.Create(Guid.NewGuid(), AtomKind.Task, "   ", "C", CognitiveMetadata.Neutral, Now);
        Result<ThoughtAtom> emptyContent = ThoughtAtom.Create(Guid.NewGuid(), AtomKind.Task, "T", "", CognitiveMetadata.Neutral, Now);

        Assert.True(emptyDump.IsFailure);
        Assert.True(emptyTitle.IsFailure);
        Assert.True(emptyContent.IsFailure);
    }

    [Fact]
    public void DeferThreeTimes_ShouldPreserveEmotionalMetadataAndFlagChronicAvoidance()
    {
        CognitiveMetadata highFrictionMeta = CognitiveMetadata.Create(
            emotionalValence: -0.7,
            arousal: 0.8,
            activationFriction: ActivationFriction.High,
            requiredEnergy: EnergyLevel.Low,
            urgency: UrgencyLevel.Soon,
            microStep: "Otworz aplikacje banku i wpisz numer faktury.").Value;

        ThoughtAtom atom = ThoughtAtom.Create(
            Guid.NewGuid(),
            AtomKind.Task,
            "Zaplacic fakture za prad",
            "Faktura za prad czeka na przelew.",
            highFrictionMeta,
            Now).Value;

        Assert.True(atom.Metadata.IsOverwhelmSignal);
        Assert.False(atom.HasChronicAvoidanceSignal);

        Assert.True(atom.Defer(Now.AddHours(1)).IsSuccess);
        Assert.True(atom.Defer(Now.AddHours(2)).IsSuccess);
        Assert.True(atom.Defer(Now.AddHours(3)).IsSuccess);

        Assert.Equal(3, atom.DeferCount);
        Assert.True(atom.HasChronicAvoidanceSignal);
        Assert.Equal(-0.7, atom.Metadata.EmotionalValence);
        Assert.Equal(0.8, atom.Metadata.Arousal);
        Assert.Equal(ActivationFriction.High, atom.Metadata.ActivationFriction);
    }

    [Fact]
    public void CompletedOrArchivedAtom_ShouldRejectFurtherDeferral()
    {
        ThoughtAtom atom = ThoughtAtom.Create(
            Guid.NewGuid(),
            AtomKind.Task,
            "Kupic mleko",
            "Kupic mleko w sklepie.",
            CognitiveMetadata.Neutral,
            Now).Value;

        Assert.True(atom.Complete(Now.AddMinutes(5)).IsSuccess);
        Result deferResult = atom.Defer(Now.AddMinutes(10));

        Assert.True(deferResult.IsFailure);
        Assert.Equal("thought_atom.cannot_defer", deferResult.Error.Code);
    }

    [Fact]
    public void ApplyReview_ShouldRejectTaskAtomWithoutSpacedRepetition()
    {
        ThoughtAtom task = ThoughtAtom.Create(
            Guid.NewGuid(),
            AtomKind.Task,
            "Zadzwonic do dentysty",
            "Umowic wizyte.",
            CognitiveMetadata.Neutral,
            Now).Value;

        Result<SpacedRepetitionState> reviewResult = task.ApplyReview(4, Now.AddDays(1));

        Assert.True(reviewResult.IsFailure);
        Assert.Equal("thought_atom.not_reviewable", reviewResult.Error.Code);
    }

    [Theory]
    [InlineData(-1.1, 0.5)]
    [InlineData(1.1, 0.5)]
    [InlineData(0.0, -0.1)]
    [InlineData(0.0, 1.2)]
    public void CognitiveMetadata_ShouldRejectOutOfRangeAffectiveSignals(double valence, double arousal)
    {
        Result<CognitiveMetadata> result = CognitiveMetadata.Create(
            valence,
            arousal,
            ActivationFriction.Medium,
            EnergyLevel.Medium);

        Assert.True(result.IsFailure);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/etc/passwd")]
    [InlineData("../outside.md")]
    [InlineData("notes/../../secret.md")]
    public void VaultLocation_ShouldRejectTraversalAndAbsolutePaths(string unsafePath)
    {
        Result<VaultLocation> result = VaultLocation.Create(unsafePath);

        Assert.True(result.IsFailure);
    }
}
