using Braindumper.Application.Abstractions;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Pipeline;

public sealed class AtomDecompositionStep
{
    private readonly ILlmGateway _llmGateway;
    private readonly IClock _clock;

    public AtomDecompositionStep(
        ILlmGateway llmGateway,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(llmGateway);
        ArgumentNullException.ThrowIfNull(clock);

        _llmGateway = llmGateway;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<DecomposedAtomDraft>>> ExecuteAsync(
        ThoughtDump dump,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dump);

        LlmCompletionRequest request = CognitivePromptBuilder.BuildDecomposeRequest(dump);
        Result<DecomposeLlmResponse> llmResult = await _llmGateway.CompleteStructuredJsonAsync<DecomposeLlmResponse>(
            request,
            cancellationToken);

        if (llmResult.IsFailure)
        {
            return Result<IReadOnlyList<DecomposedAtomDraft>>.Failure(llmResult.Error);
        }

        IReadOnlyList<DecomposedAtomDto>? rawAtoms = llmResult.Value.Atoms;
        if (rawAtoms is null || rawAtoms.Count == 0)
        {
            return Result<IReadOnlyList<DecomposedAtomDraft>>.Failure(
                Error.ExternalFailure("pipeline.empty_decomposition", "Dekompozycja LLM nie wygenerowała żadnych atomów myśli."));
        }

        DateTimeOffset now = _clock.UtcNow;
        List<DecomposedAtomDraft> drafts = new(rawAtoms.Count);

        foreach (DecomposedAtomDto dto in rawAtoms)
        {
            Result<DecomposedAtomDraft> draftResult = BuildDraftFromDto(dump.Id, dto, now);
            if (draftResult.IsSuccess)
            {
                drafts.Add(draftResult.Value);
            }
        }

        if (drafts.Count == 0)
        {
            return Result<IReadOnlyList<DecomposedAtomDraft>>.Failure(
                Error.ExternalFailure("pipeline.invalid_decomposition", "Żaden z wygenerowanych atomów myśli nie był poprawny."));
        }

        return Result<IReadOnlyList<DecomposedAtomDraft>>.Success(drafts);
    }

    private static Result<DecomposedAtomDraft> BuildDraftFromDto(
        Guid dumpId,
        DecomposedAtomDto dto,
        DateTimeOffset now)
    {
        string title = string.IsNullOrWhiteSpace(dto.Title) ? "Notatka bez tytułu" : dto.Title.Trim();
        string content = string.IsNullOrWhiteSpace(dto.Content) ? title : dto.Content.Trim();

        AtomKind kind = ParseEnum(dto.Kind, AtomKind.Task);
        ActivationFriction friction = ParseEnum(dto.ActivationFriction, ActivationFriction.Low);
        EnergyLevel requiredEnergy = ParseEnum(dto.RequiredEnergy, EnergyLevel.Medium);
        UrgencyLevel urgency = ParseEnum(dto.Urgency, UrgencyLevel.None);

        double valence = double.IsFinite(dto.EmotionalValence) ? Math.Clamp(dto.EmotionalValence, -1.0, 1.0) : 0.0;
        double arousal = double.IsFinite(dto.Arousal) ? Math.Clamp(dto.Arousal, 0.0, 1.0) : 0.3;

        Result<CognitiveMetadata> metadataResult = CognitiveMetadata.Create(
            valence,
            arousal,
            friction,
            requiredEnergy,
            urgency,
            dto.DueAt,
            dto.MicroStep,
            dto.MnemonicCue);

        if (metadataResult.IsFailure)
        {
            return Result<DecomposedAtomDraft>.Failure(metadataResult.Error);
        }

        Result<ThoughtAtom> atomResult = ThoughtAtom.Create(
            dumpId,
            kind,
            title,
            content,
            metadataResult.Value,
            now,
            dto.Tags);

        return atomResult.Map(atom => new DecomposedAtomDraft(
            atom,
            dto.HasUnclearGoal,
            dto.RuleName,
            dto.RuleTrigger,
            dto.RuleInstructions));
    }

    private static TEnum ParseEnum<TEnum>(string? value, TEnum fallback)
        where TEnum : struct, Enum =>
        !string.IsNullOrWhiteSpace(value) && Enum.TryParse(value.Trim(), ignoreCase: true, out TEnum parsed)
            ? parsed
            : fallback;
}
