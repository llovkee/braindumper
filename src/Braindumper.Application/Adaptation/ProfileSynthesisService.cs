using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Application.Options;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Microsoft.Extensions.Options;

namespace Braindumper.Application.Adaptation;

public sealed class ProfileSynthesisService : IProfileSynthesisService
{
    public const string PeakFocusHoursKey = "PeakFocusHours";
    public const string EveningEnergyPatternKey = "EveningEnergyPattern";
    public const string AvoidedTopicsKey = "AvoidedTopics";

    private const int LookbackDays = 30;

    private readonly IUserProfileRepository _profileRepository;
    private readonly IThoughtAtomRepository _atomRepository;
    private readonly ICognitiveStateEstimator _stateEstimator;
    private readonly IRealtimeEventPublisher _eventPublisher;
    private readonly IClock _clock;
    private readonly SurfacingOptions _surfacingOptions;

    public ProfileSynthesisService(
        IUserProfileRepository profileRepository,
        IThoughtAtomRepository atomRepository,
        ICognitiveStateEstimator stateEstimator,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        IOptions<SurfacingOptions>? surfacingOptions = null)
    {
        ArgumentNullException.ThrowIfNull(profileRepository);
        ArgumentNullException.ThrowIfNull(atomRepository);
        ArgumentNullException.ThrowIfNull(stateEstimator);
        ArgumentNullException.ThrowIfNull(eventPublisher);
        ArgumentNullException.ThrowIfNull(clock);

        _profileRepository = profileRepository;
        _atomRepository = atomRepository;
        _stateEstimator = stateEstimator;
        _eventPublisher = eventPublisher;
        _clock = clock;
        _surfacingOptions = surfacingOptions?.Value ?? new SurfacingOptions();
    }

    public async Task<Result<ProfileSynthesisReport>> SynthesizeAsync(CancellationToken cancellationToken = default)
    {
        DateTimeOffset now = _clock.UtcNow;
        DateTimeOffset since = now.AddDays(-LookbackDays);

        UserProfile profile = await _profileRepository.GetProfileAsync(cancellationToken);
        IReadOnlyList<BehavioralEvent> events = await _profileRepository.GetRecentEventsAsync(since, limit: 500, cancellationToken);
        IReadOnlyList<ThoughtAtom> activeAtoms = await _atomRepository.GetByLifecycleStatesAsync(
            [AtomLifecycleState.Active, AtomLifecycleState.Deferred],
            limit: 200,
            cancellationToken);

        IReadOnlyList<InferredTraitCandidate> candidates = BehavioralEventAnalyzer.Analyze(
            events,
            activeAtoms,
            _surfacingOptions.AvoidanceDeferThreshold);

        int traitsUpdated = await ApplyTraitCandidatesAsync(profile.InferredTraits, candidates, now, cancellationToken);

        CognitiveStateSnapshot updatedState = _stateEstimator.Estimate(
            new CognitiveStateInput(profile.CurrentState, events, now));
        Result stateSaveResult = await _profileRepository.SaveCurrentStateAsync(updatedState, cancellationToken);
        if (stateSaveResult.IsFailure)
        {
            return Result<ProfileSynthesisReport>.Failure(stateSaveResult.Error);
        }

        await _eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.ProfileUpdated,
                now,
                new { section = "profile_synthesis", eventsAnalyzed = events.Count, traitsUpdated }),
            cancellationToken);

        return Result<ProfileSynthesisReport>.Success(
            new ProfileSynthesisReport(now, events.Count, traitsUpdated, updatedState));
    }

    private async Task<int> ApplyTraitCandidatesAsync(
        IReadOnlyList<BehavioralTrait> existingTraits,
        IReadOnlyList<InferredTraitCandidate> candidates,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        Dictionary<string, BehavioralTrait> existingByKey = existingTraits
            .GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        int updatedCount = 0;

        foreach (InferredTraitCandidate candidate in candidates)
        {
            bool saved = existingByKey.TryGetValue(candidate.Key, out BehavioralTrait? existing)
                ? await TryRefreshExistingTraitAsync(existing, candidate, now, cancellationToken)
                : await TryCreateNewTraitAsync(candidate, now, cancellationToken);

            if (saved)
            {
                updatedCount++;
            }
        }

        return updatedCount;
    }

    private async Task<bool> TryRefreshExistingTraitAsync(
        BehavioralTrait existing,
        InferredTraitCandidate candidate,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (existing.OverrideState is TraitOverrideState.Pinned or TraitOverrideState.Dismissed)
        {
            return false;
        }

        Result refresh = existing.RefreshInference(candidate.Value, candidate.Confidence, candidate.EvidenceSummary, now);
        if (refresh.IsFailure)
        {
            return false;
        }

        Result save = await _profileRepository.UpsertTraitAsync(existing, cancellationToken);
        return save.IsSuccess;
    }

    private async Task<bool> TryCreateNewTraitAsync(
        InferredTraitCandidate candidate,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        Result<BehavioralTrait> created = BehavioralTrait.Create(
            candidate.Key,
            candidate.Value,
            candidate.Confidence,
            candidate.EvidenceSummary,
            now);

        if (created.IsFailure)
        {
            return false;
        }

        Result save = await _profileRepository.UpsertTraitAsync(created.Value, cancellationToken);
        return save.IsSuccess;
    }
}
