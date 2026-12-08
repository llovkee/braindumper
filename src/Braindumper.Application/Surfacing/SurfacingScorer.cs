using Braindumper.Application.Abstractions;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Surfacing;

internal static class SurfacingScorer
{
    public static bool IsSafeForOverwhelmedMode(ThoughtAtom atom) =>
        !string.IsNullOrWhiteSpace(atom.Metadata.MicroStep)
        || (atom.Metadata.ActivationFriction == ActivationFriction.Low
            && atom.Metadata.RequiredEnergy <= EnergyLevel.Low);

    public static bool IsEligibleForEnergy(ThoughtAtom atom, EnergyLevel effectiveEnergy) =>
        !(effectiveEnergy == EnergyLevel.Low
            && atom.Metadata.RequiredEnergy == EnergyLevel.High
            && string.IsNullOrWhiteSpace(atom.Metadata.MicroStep));

    public static double ScoreOverwhelmed(ThoughtAtom atom)
    {
        double score = atom.Metadata.ActivationFriction switch
        {
            ActivationFriction.Low => 4.0,
            ActivationFriction.Medium => 2.0,
            _ => 0.5
        };

        if (!string.IsNullOrWhiteSpace(atom.Metadata.MicroStep))
        {
            score += 2.5;
        }

        score += atom.Metadata.RequiredEnergy switch
        {
            EnergyLevel.Overwhelmed => 2.0,
            EnergyLevel.Low => 1.5,
            EnergyLevel.Medium => 0.5,
            _ => 0.0
        };

        if (atom.Metadata.Urgency == UrgencyLevel.Deadline)
        {
            score += 0.5;
        }

        return Math.Round(score, 2);
    }

    public static double ScoreStandard(ThoughtAtom atom, EnergyLevel effectiveEnergy, DateTimeOffset now)
    {
        CognitiveMetadata meta = atom.Metadata;
        bool hasMicroStep = !string.IsNullOrWhiteSpace(meta.MicroStep);

        double score = ScoreEnergyAlignment(meta.RequiredEnergy, effectiveEnergy, hasMicroStep)
            + ScoreFriction(meta.ActivationFriction, effectiveEnergy, hasMicroStep)
            + ScoreGentleTiming(meta.Urgency, meta.DueAt, now);

        return Math.Round(score, 2);
    }

    public static SurfacedItem BuildItem(
        ThoughtAtom atom,
        double score,
        EnergyLevel effectiveEnergy,
        int avoidanceDeferThreshold,
        bool forceMicroStepOnly)
    {
        int threshold = Math.Max(1, avoidanceDeferThreshold);
        bool suggestRelease = atom.DeferCount >= threshold;
        bool hasMicroStep = !string.IsNullOrWhiteSpace(atom.Metadata.MicroStep);

        bool showMicroStepOnly = forceMicroStepOnly
            || (effectiveEnergy == EnergyLevel.Low && hasMicroStep)
            || (atom.Metadata.ActivationFriction == ActivationFriction.High && hasMicroStep);

        string reason = BuildSupportiveReason(atom, effectiveEnergy, suggestRelease, hasMicroStep);
        return new SurfacedItem(atom, score, reason, showMicroStepOnly, suggestRelease);
    }

    private static double ScoreEnergyAlignment(EnergyLevel required, EnergyLevel effective, bool hasMicroStep)
    {
        if (required == effective)
        {
            return 3.0;
        }

        int diff = (int)required - (int)effective;
        if (diff < 0)
        {
            return 2.0 + (diff * 0.3);
        }

        double penalty = -2.5 * diff;
        return hasMicroStep ? penalty + 1.0 : penalty;
    }

    private static double ScoreFriction(ActivationFriction friction, EnergyLevel effective, bool hasMicroStep) =>
        friction switch
        {
            ActivationFriction.Low => 1.5,
            ActivationFriction.Medium => effective >= EnergyLevel.Medium ? 0.7 : -0.4,
            ActivationFriction.High => hasMicroStep ? 0.4 : -1.5,
            _ => 0.0
        };

    private static double ScoreGentleTiming(UrgencyLevel urgency, DateTimeOffset? dueAt, DateTimeOffset now)
    {
        if (urgency == UrgencyLevel.Deadline || (dueAt.HasValue && dueAt.Value <= now.AddHours(48)))
        {
            return 2.0;
        }

        if (urgency == UrgencyLevel.Soon || (dueAt.HasValue && dueAt.Value <= now.AddDays(7)))
        {
            return 1.0;
        }

        return 0.0;
    }

    private static string BuildSupportiveReason(
        ThoughtAtom atom,
        EnergyLevel effectiveEnergy,
        bool suggestRelease,
        bool hasMicroStep)
    {
        if (suggestRelease)
        {
            return hasMicroStep
                ? "Odkładane kilka razy — zacznij od 2-min kroku albo odpuść bez winy."
                : "Odkładane kilka razy — rozbij na 2-min krok albo odpuść bez winy.";
        }

        if (effectiveEnergy == EnergyLevel.Overwhelmed)
        {
            return hasMicroStep
                ? "Najprostszy 2-min mikrokrok na spokojny start."
                : "Lekkie działanie o niskim tarciu na obecny poziom obciążenia.";
        }

        if (atom.Metadata.Urgency == UrgencyLevel.Deadline || atom.Metadata.DueAt.HasValue)
        {
            return "Zbliża się ważny moment — dobry czas na spokojny krok.";
        }

        return atom.Metadata.RequiredEnergy == effectiveEnergy
            ? "Dobrze dopasowane do bieżącego poziomu energii."
            : "Spokojna propozycja w zasięgu Twojej energii.";
    }
}
