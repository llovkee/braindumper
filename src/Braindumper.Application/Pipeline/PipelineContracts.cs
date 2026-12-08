using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Pipeline;

public sealed record DecomposeLlmResponse(
    IReadOnlyList<DecomposedAtomDto>? Atoms);

public sealed record DecomposedAtomDto(
    string? Kind,
    string? Title,
    string? Content,
    IReadOnlyList<string>? Tags = null,
    double EmotionalValence = 0.0,
    double Arousal = 0.3,
    string? ActivationFriction = null,
    string? RequiredEnergy = null,
    string? Urgency = null,
    DateTimeOffset? DueAt = null,
    string? MicroStep = null,
    string? MnemonicCue = null,
    bool HasUnclearGoal = false,
    string? RuleName = null,
    string? RuleTrigger = null,
    string? RuleInstructions = null);

public sealed record EnrichAtomLlmResponse(
    string? Title = null,
    string? NormalizedContent = null,
    string? MicroStep = null,
    string? MnemonicCue = null,
    string? Observations = null,
    string? Emotions = null,
    IReadOnlyList<string>? Tags = null,
    string? RuleName = null,
    string? RuleTrigger = null,
    string? RuleInstructions = null,
    string? RuleChangeSummary = null);

public sealed record ActionPlanLlmResponse(
    IReadOnlyList<PlannedActionDto>? Actions);

public sealed record PlannedActionDto(
    string? ActionType,
    int? AtomIndex = null,
    string? HumanSummary = null,
    string? Reason = null,
    JsonElement? Payload = null);

public sealed record DecomposedAtomDraft(
    ThoughtAtom Atom,
    bool HasUnclearGoal,
    string? RuleName,
    string? RuleTrigger,
    string? RuleInstructions);

public sealed record PipelineContext(
    UserProfile Profile,
    IReadOnlyList<SemanticSearchMatch> RelatedNotes);
