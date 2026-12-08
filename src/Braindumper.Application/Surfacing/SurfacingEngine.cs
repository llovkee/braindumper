using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;
using Microsoft.Extensions.Options;

namespace Braindumper.Application.Surfacing;

public sealed class SurfacingEngine : ISurfacingEngine
{
    private const int AbsoluteMaxFocusItems = 5;
    private const int AbsoluteMaxOverwhelmedItems = 2;

    private readonly IThoughtAtomRepository _atomRepository;
    private readonly IUserProfileRepository _profileRepository;
    private readonly IClock _clock;
    private readonly SurfacingOptions _options;

    public SurfacingEngine(
        IThoughtAtomRepository atomRepository,
        IUserProfileRepository profileRepository,
        IClock clock,
        IOptions<SurfacingOptions>? options = null)
    {
        ArgumentNullException.ThrowIfNull(atomRepository);
        ArgumentNullException.ThrowIfNull(profileRepository);
        ArgumentNullException.ThrowIfNull(clock);

        _atomRepository = atomRepository;
        _profileRepository = profileRepository;
        _clock = clock;
        _options = options?.Value ?? new SurfacingOptions();
    }

    public async Task<SurfacingPlan> BuildSurfacePlanAsync(
        EnergyLevel? energyOverride = null,
        int? maxItems = null,
        CancellationToken cancellationToken = default)
    {
        DateTimeOffset now = _clock.UtcNow;
        CognitiveStateSnapshot state = await _profileRepository.GetCurrentStateAsync(cancellationToken);

        EnergyLevel effectiveEnergy = ResolveEffectiveEnergy(state, energyOverride);
        FocusMode focusMode = ResolveFocusMode(state, effectiveEnergy, energyOverride.HasValue);

        IReadOnlyList<ThoughtAtom> rawAtoms = await _atomRepository.GetByLifecycleStatesAsync(
            [AtomLifecycleState.Active, AtomLifecycleState.Deferred],
            limit: 200,
            cancellationToken);

        List<ThoughtAtom> candidates = FilterActionableCandidates(rawAtoms, now);
        List<SurfacedItem> focusItems = effectiveEnergy == EnergyLevel.Overwhelmed
            ? BuildOverwhelmedPlan(candidates, maxItems)
            : BuildStandardPlan(candidates, effectiveEnergy, maxItems, now);

        IReadOnlyList<ThoughtAtom> dueReviews = effectiveEnergy == EnergyLevel.Overwhelmed
            ? []
            : await LoadDueReviewsAsync(now, cancellationToken);

        return new SurfacingPlan(effectiveEnergy, focusMode, now, focusItems, dueReviews);
    }

    private static EnergyLevel ResolveEffectiveEnergy(CognitiveStateSnapshot state, EnergyLevel? energyOverride)
    {
        if (energyOverride.HasValue)
        {
            return energyOverride.Value;
        }

        return state.IsOverwhelmed ? EnergyLevel.Overwhelmed : state.EnergyLevel;
    }

    private static FocusMode ResolveFocusMode(
        CognitiveStateSnapshot state,
        EnergyLevel effectiveEnergy,
        bool hasOverride)
    {
        if (effectiveEnergy == EnergyLevel.Overwhelmed)
        {
            return FocusMode.Recovery;
        }

        if (!hasOverride)
        {
            return state.FocusMode;
        }

        return effectiveEnergy switch
        {
            EnergyLevel.Low => FocusMode.LightTasks,
            EnergyLevel.High => FocusMode.DeepWork,
            _ => FocusMode.Capture
        };
    }

    private static List<ThoughtAtom> FilterActionableCandidates(
        IReadOnlyList<ThoughtAtom> atoms,
        DateTimeOffset now)
    {
        List<ThoughtAtom> eligible = [];
        foreach (ThoughtAtom atom in atoms)
        {
            if (atom.Kind is AtomKind.Reflection or AtomKind.MetaRule or AtomKind.Knowledge)
            {
                continue;
            }

            if (atom.LifecycleState == AtomLifecycleState.Deferred
                && atom.DeferredUntil.HasValue
                && atom.DeferredUntil.Value > now)
            {
                continue;
            }

            eligible.Add(atom);
        }

        return eligible;
    }

    private List<SurfacedItem> BuildOverwhelmedPlan(List<ThoughtAtom> candidates, int? maxItems)
    {
        int limit = Math.Clamp(
            maxItems ?? _options.OverwhelmedMaxItems,
            1,
            AbsoluteMaxOverwhelmedItems);

        return candidates
            .Where(SurfacingScorer.IsSafeForOverwhelmedMode)
            .Select(atom => SurfacingScorer.BuildItem(
                atom,
                SurfacingScorer.ScoreOverwhelmed(atom),
                EnergyLevel.Overwhelmed,
                _options.AvoidanceDeferThreshold,
                forceMicroStepOnly: true))
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Atom.Metadata.ActivationFriction)
            .ThenBy(item => item.Atom.Metadata.RequiredEnergy)
            .Take(limit)
            .ToList();
    }

    private List<SurfacedItem> BuildStandardPlan(
        List<ThoughtAtom> candidates,
        EnergyLevel effectiveEnergy,
        int? maxItems,
        DateTimeOffset now)
    {
        int configuredLimit = Math.Clamp(_options.DefaultMaxItems, 1, AbsoluteMaxFocusItems);
        int limit = Math.Clamp(maxItems ?? configuredLimit, 1, AbsoluteMaxFocusItems);

        return candidates
            .Where(atom => SurfacingScorer.IsEligibleForEnergy(atom, effectiveEnergy))
            .Select(atom => SurfacingScorer.BuildItem(
                atom,
                SurfacingScorer.ScoreStandard(atom, effectiveEnergy, now),
                effectiveEnergy,
                _options.AvoidanceDeferThreshold,
                forceMicroStepOnly: false))
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Atom.Metadata.ActivationFriction)
            .ThenBy(item => item.Atom.CreatedAt)
            .Take(limit)
            .ToList();
    }

    private async Task<IReadOnlyList<ThoughtAtom>> LoadDueReviewsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        int maxReviews = Math.Clamp(_options.MaxDueReviews, 0, AbsoluteMaxFocusItems);
        if (maxReviews == 0)
        {
            return [];
        }

        IReadOnlyList<ThoughtAtom> due = await _atomRepository.GetDueForReviewAsync(
            now,
            limit: maxReviews * 2,
            cancellationToken);

        return due
            .Where(atom => atom.Kind == AtomKind.Knowledge
                && atom.SpacedRepetition is not null
                && atom.SpacedRepetition.IsDue(now))
            .OrderBy(atom => atom.SpacedRepetition!.NextReviewAt)
            .ThenBy(atom => atom.SpacedRepetition!.EaseFactor)
            .Take(maxReviews)
            .ToList();
    }
}
