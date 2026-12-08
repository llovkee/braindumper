using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Adaptation;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Braindumper.Application.Pipeline;

public sealed class CognitivePipeline : ICognitivePipeline
{
    private const int RelatedNotesTopK = 5;

    private readonly IThoughtDumpRepository _dumpRepository;
    private readonly IUserProfileRepository _profileRepository;
    private readonly ISemanticSearchService _semanticSearchService;
    private readonly ILlmGateway _llmGateway;
    private readonly ICognitiveStateEstimator _stateEstimator;
    private readonly IRealtimeEventPublisher _eventPublisher;
    private readonly AtomDecompositionStep _decompositionStep;
    private readonly AtomEnrichmentStep _enrichmentStep;
    private readonly AtomPersistenceStep _persistenceStep;
    private readonly ActionPlanningStep _actionPlanningStep;
    private readonly IClock _clock;
    private readonly ILogger<CognitivePipeline> _logger;

    public CognitivePipeline(
        IThoughtDumpRepository dumpRepository,
        IUserProfileRepository profileRepository,
        ISemanticSearchService semanticSearchService,
        ILlmGateway llmGateway,
        ICognitiveStateEstimator stateEstimator,
        IRealtimeEventPublisher eventPublisher,
        AtomDecompositionStep decompositionStep,
        AtomEnrichmentStep enrichmentStep,
        AtomPersistenceStep persistenceStep,
        ActionPlanningStep actionPlanningStep,
        IClock clock,
        ILogger<CognitivePipeline>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(dumpRepository);
        ArgumentNullException.ThrowIfNull(profileRepository);
        ArgumentNullException.ThrowIfNull(semanticSearchService);
        ArgumentNullException.ThrowIfNull(llmGateway);
        ArgumentNullException.ThrowIfNull(stateEstimator);
        ArgumentNullException.ThrowIfNull(eventPublisher);
        ArgumentNullException.ThrowIfNull(decompositionStep);
        ArgumentNullException.ThrowIfNull(enrichmentStep);
        ArgumentNullException.ThrowIfNull(persistenceStep);
        ArgumentNullException.ThrowIfNull(actionPlanningStep);
        ArgumentNullException.ThrowIfNull(clock);

        _dumpRepository = dumpRepository;
        _profileRepository = profileRepository;
        _semanticSearchService = semanticSearchService;
        _llmGateway = llmGateway;
        _stateEstimator = stateEstimator;
        _eventPublisher = eventPublisher;
        _decompositionStep = decompositionStep;
        _enrichmentStep = enrichmentStep;
        _persistenceStep = persistenceStep;
        _actionPlanningStep = actionPlanningStep;
        _clock = clock;
        _logger = logger ?? NullLogger<CognitivePipeline>.Instance;
    }

    public async Task<Result<PipelineRunResult>> ProcessDumpAsync(
        Guid dumpId,
        CancellationToken cancellationToken = default)
    {
        ThoughtDump? dump = await _dumpRepository.GetByIdAsync(dumpId, cancellationToken);
        if (dump is null)
        {
            return Result<PipelineRunResult>.Failure(
                Error.NotFound("thought_dump.not_found", $"Nie znaleziono zrzutu myśli '{dumpId}'."));
        }

        Result startResult = dump.MarkProcessing();
        if (startResult.IsFailure)
        {
            return Result<PipelineRunResult>.Failure(startResult.Error);
        }

        await _dumpRepository.UpdateAsync(dump, cancellationToken);
        PipelineLog.DumpProcessingStarted(_logger, dump.Id, dump.SourceChannel);

        // Step 1: Decompose
        Result<IReadOnlyList<DecomposedAtomDraft>> decomposed = await _decompositionStep.ExecuteAsync(dump, cancellationToken);
        if (decomposed.IsFailure)
        {
            return await FailDumpAsync(dump, decomposed.Error, cancellationToken);
        }

        // Step 2: Contextualize
        PipelineContext context = await ContextualizeAsync(dump, cancellationToken);

        // Step 3: Enrich (Level 0+1)
        EnrichmentStepResult enriched = await _enrichmentStep.ExecuteAsync(decomposed.Value, context, cancellationToken);

        // Step 4: Persist & Link
        Result<IReadOnlyList<ThoughtAtom>> persisted = await _persistenceStep.ExecuteAsync(
            enriched.Atoms,
            context,
            cancellationToken);
        if (persisted.IsFailure)
        {
            return await FailDumpAsync(dump, persisted.Error, cancellationToken);
        }

        // Step 5: Plan Actions & MetaRule Proposals (Level 3b)
        IReadOnlyList<ActionProposal> allProposals = await _actionPlanningStep.ExecuteAsync(
            dump,
            persisted.Value,
            enriched.MetaRuleProposalDrafts,
            context,
            cancellationToken);

        return await CompleteDumpAsync(dump, context.Profile, persisted.Value, allProposals, cancellationToken);
    }

    private async Task<PipelineContext> ContextualizeAsync(
        ThoughtDump dump,
        CancellationToken cancellationToken)
    {
        UserProfile profile = await _profileRepository.GetProfileAsync(cancellationToken);

        Result<float[]> queryEmbeddingResult = await _llmGateway.GenerateEmbeddingAsync(dump.RawContent, cancellationToken);
        float[]? queryEmbedding = queryEmbeddingResult.IsSuccess ? queryEmbeddingResult.Value : null;

        IReadOnlyList<SemanticSearchMatch> relatedNotes = await _semanticSearchService.SearchHybridAsync(
            dump.RawContent,
            queryEmbedding,
            RelatedNotesTopK,
            cancellationToken);

        return new PipelineContext(profile, relatedNotes);
    }

    private async Task<Result<PipelineRunResult>> CompleteDumpAsync(
        ThoughtDump dump,
        UserProfile profile,
        IReadOnlyList<ThoughtAtom> atoms,
        IReadOnlyList<ActionProposal> proposals,
        CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;
        dump.MarkProcessed(now);
        await _dumpRepository.UpdateAsync(dump, cancellationToken);

        await RecordDumpBehavioralSignalsAsync(dump, profile, atoms, now, cancellationToken);

        PipelineLog.DumpProcessingCompleted(_logger, dump.Id, atoms.Count, proposals.Count);
        await _eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.DumpProcessed,
                now,
                new { dumpId = dump.Id, atomCount = atoms.Count, proposalCount = proposals.Count }),
            cancellationToken);

        return Result<PipelineRunResult>.Success(new PipelineRunResult(dump.Id, atoms, proposals));
    }

    private async Task RecordDumpBehavioralSignalsAsync(
        ThoughtDump dump,
        UserProfile profile,
        IReadOnlyList<ThoughtAtom> atoms,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        List<CognitiveMetadata> metadataList = atoms.Select(a => a.Metadata).ToList();
        string eventPayload = JsonSerializer.Serialize(new
        {
            atomCount = atoms.Count,
            isOverwhelmSignal = metadataList.Any(m => m.IsOverwhelmSignal),
            emotionalValence = metadataList.Count > 0 ? metadataList.Average(m => m.EmotionalValence) : 0.0,
            arousal = metadataList.Count > 0 ? metadataList.Max(m => m.Arousal) : 0.3
        });

        Result<BehavioralEvent> dumpEvent = BehavioralEvent.Create(
            BehavioralEventType.DumpCaptured,
            now,
            dump.Id,
            eventPayload);
        if (dumpEvent.IsSuccess)
        {
            await _profileRepository.AppendEventAsync(dumpEvent.Value, cancellationToken);
        }

        IReadOnlyList<BehavioralEvent> recentEvents = await _profileRepository.GetRecentEventsAsync(
            now.AddHours(-3),
            limit: 50,
            cancellationToken);

        CognitiveStateSnapshot estimated = _stateEstimator.Estimate(new CognitiveStateInput(
            profile.CurrentState,
            recentEvents,
            now,
            dump.OptionalSelfReportedState,
            metadataList));

        await _profileRepository.SaveCurrentStateAsync(estimated, cancellationToken);
    }

    private async Task<Result<PipelineRunResult>> FailDumpAsync(
        ThoughtDump dump,
        Error error,
        CancellationToken cancellationToken)
    {
        dump.MarkFailed(error.Message);
        await _dumpRepository.UpdateAsync(dump, cancellationToken);
        PipelineLog.DumpProcessingFailed(_logger, dump.Id, error.Code, error.Message);

        await _eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.DumpFailed,
                _clock.UtcNow,
                new { dumpId = dump.Id, errorCode = error.Code, errorMessage = error.Message }),
            cancellationToken);

        return Result<PipelineRunResult>.Failure(error);
    }
}
