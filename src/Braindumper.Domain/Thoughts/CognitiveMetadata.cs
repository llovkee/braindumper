using Braindumper.Domain.Common;

namespace Braindumper.Domain.Thoughts;

public enum ActivationFriction
{
    Low = 0,
    Medium = 1,
    High = 2
}

public enum EnergyLevel
{
    Overwhelmed = 0,
    Low = 1,
    Medium = 2,
    High = 3
}

public enum UrgencyLevel
{
    None = 0,
    Soon = 1,
    Deadline = 2
}

public sealed record CognitiveMetadata
{
    private CognitiveMetadata(
        double emotionalValence,
        double arousal,
        ActivationFriction activationFriction,
        EnergyLevel requiredEnergy,
        UrgencyLevel urgency,
        DateTimeOffset? dueAt,
        string? microStep,
        string? mnemonicCue)
    {
        EmotionalValence = emotionalValence;
        Arousal = arousal;
        ActivationFriction = activationFriction;
        RequiredEnergy = requiredEnergy;
        Urgency = urgency;
        DueAt = dueAt;
        MicroStep = microStep;
        MnemonicCue = mnemonicCue;
    }

    public double EmotionalValence { get; }

    public double Arousal { get; }

    public ActivationFriction ActivationFriction { get; }

    public EnergyLevel RequiredEnergy { get; }

    public UrgencyLevel Urgency { get; }

    public DateTimeOffset? DueAt { get; }

    public string? MicroStep { get; }

    public string? MnemonicCue { get; }

    public bool IsOverwhelmSignal =>
        ActivationFriction == ActivationFriction.High
        || (EmotionalValence <= -0.5 && Arousal >= 0.7);

    public static CognitiveMetadata Neutral { get; } = new(
        emotionalValence: 0.0,
        arousal: 0.3,
        activationFriction: ActivationFriction.Low,
        requiredEnergy: EnergyLevel.Medium,
        urgency: UrgencyLevel.None,
        dueAt: null,
        microStep: null,
        mnemonicCue: null);

    public static Result<CognitiveMetadata> Create(
        double emotionalValence,
        double arousal,
        ActivationFriction activationFriction,
        EnergyLevel requiredEnergy,
        UrgencyLevel urgency = UrgencyLevel.None,
        DateTimeOffset? dueAt = null,
        string? microStep = null,
        string? mnemonicCue = null)
    {
        if (double.IsNaN(emotionalValence) || double.IsInfinity(emotionalValence) || emotionalValence is < -1.0 or > 1.0)
        {
            return Result<CognitiveMetadata>.Failure(
                Error.Validation("cognitive_metadata.invalid_valence", "Walencja emocjonalna musi mieścić się w zakresie -1.0 do 1.0."));
        }

        if (double.IsNaN(arousal) || double.IsInfinity(arousal) || arousal is < 0.0 or > 1.0)
        {
            return Result<CognitiveMetadata>.Failure(
                Error.Validation("cognitive_metadata.invalid_arousal", "Poziom pobudzenia musi mieścić się w zakresie 0.0-1.0."));
        }

        string? normalizedMicroStep = NormalizeOptionalText(microStep);
        string? normalizedMnemonicCue = NormalizeOptionalText(mnemonicCue);

        return Result<CognitiveMetadata>.Success(new CognitiveMetadata(
            emotionalValence,
            arousal,
            activationFriction,
            requiredEnergy,
            urgency,
            dueAt,
            normalizedMicroStep,
            normalizedMnemonicCue));
    }

    public CognitiveMetadata WithMicroStep(string? microStep) =>
        new(
            EmotionalValence,
            Arousal,
            ActivationFriction,
            RequiredEnergy,
            Urgency,
            DueAt,
            NormalizeOptionalText(microStep),
            MnemonicCue);

    public CognitiveMetadata WithMnemonicCue(string? mnemonicCue) =>
        new(
            EmotionalValence,
            Arousal,
            ActivationFriction,
            RequiredEnergy,
            Urgency,
            DueAt,
            MicroStep,
            NormalizeOptionalText(mnemonicCue));

    private static string? NormalizeOptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
