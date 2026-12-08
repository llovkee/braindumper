using System.Text;
using Braindumper.Application.Abstractions;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Braindumper.Application.Pipeline;

public sealed record MetaRuleProposalDraft(
    Guid SourceAtomId,
    RuleUpsertRequest Request);

public sealed record EnrichmentStepResult(
    IReadOnlyList<ThoughtAtom> Atoms,
    IReadOnlyList<MetaRuleProposalDraft> MetaRuleProposalDrafts);

public sealed class AtomEnrichmentStep
{
    private readonly ILlmGateway _llmGateway;
    private readonly IClock _clock;
    private readonly ILogger<AtomEnrichmentStep> _logger;

    public AtomEnrichmentStep(
        ILlmGateway llmGateway,
        IClock clock,
        ILogger<AtomEnrichmentStep>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(llmGateway);
        ArgumentNullException.ThrowIfNull(clock);

        _llmGateway = llmGateway;
        _clock = clock;
        _logger = logger ?? NullLogger<AtomEnrichmentStep>.Instance;
    }

    public async Task<EnrichmentStepResult> ExecuteAsync(
        IReadOnlyList<DecomposedAtomDraft> drafts,
        PipelineContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        ArgumentNullException.ThrowIfNull(context);

        List<ThoughtAtom> enrichedAtoms = new(drafts.Count);
        List<MetaRuleProposalDraft> metaRuleDrafts = [];

        foreach (DecomposedAtomDraft draft in drafts)
        {
            EnrichAtomLlmResponse? response = await TryEnrichViaLlmAsync(draft, context, cancellationToken);
            ThoughtAtom atom = draft.Atom;
            ApplyEnrichmentByKind(atom, draft, response);
            enrichedAtoms.Add(atom);

            if (atom.Kind == AtomKind.MetaRule)
            {
                metaRuleDrafts.Add(BuildMetaRuleProposalDraft(atom, draft, response));
            }
        }

        return new EnrichmentStepResult(enrichedAtoms, metaRuleDrafts);
    }

    private async Task<EnrichAtomLlmResponse?> TryEnrichViaLlmAsync(
        DecomposedAtomDraft draft,
        PipelineContext context,
        CancellationToken cancellationToken)
    {
        LlmCompletionRequest request = CognitivePromptBuilder.BuildEnrichRequest(draft, context);
        Result<EnrichAtomLlmResponse> result = await _llmGateway.CompleteStructuredJsonAsync<EnrichAtomLlmResponse>(
            request,
            cancellationToken);

        if (result.IsSuccess)
        {
            return result.Value;
        }

        PipelineLog.EnrichmentFallbackUsed(_logger, draft.Atom.Id, draft.Atom.Kind, result.Error.Code);
        return null;
    }

    private void ApplyEnrichmentByKind(
        ThoughtAtom atom,
        DecomposedAtomDraft draft,
        EnrichAtomLlmResponse? response)
    {
        string title = FirstNonEmpty(response?.Title, atom.Title) ?? atom.Title;
        string content = ResolveEnrichedContent(atom, response);
        CognitiveMetadata metadata = ResolveEnrichedMetadata(atom, draft, response, title);
        IEnumerable<string>? tags = MergeTags(atom.Tags, response?.Tags);

        atom.UpdateEnrichment(title, content, metadata, _clock.UtcNow, tags);
    }

    private static string ResolveEnrichedContent(ThoughtAtom atom, EnrichAtomLlmResponse? response)
    {
        if (atom.Kind == AtomKind.Reflection
            && (!string.IsNullOrWhiteSpace(response?.Observations) || !string.IsNullOrWhiteSpace(response?.Emotions)))
        {
            return FormatReflectionContent(response.Observations, response.Emotions, atom.NormalizedContent);
        }

        return FirstNonEmpty(response?.NormalizedContent, atom.NormalizedContent) ?? atom.NormalizedContent;
    }

    private static string FormatReflectionContent(string? observations, string? emotions, string fallbackContent)
    {
        StringBuilder builder = new();
        builder.AppendLine("### Obserwacje");
        builder.AppendLine(string.IsNullOrWhiteSpace(observations) ? fallbackContent : observations.Trim());
        builder.AppendLine();
        builder.AppendLine("### Emocje");
        builder.AppendLine(string.IsNullOrWhiteSpace(emotions) ? "Zanotowane bez oceniania." : emotions.Trim());
        return builder.ToString().TrimEnd();
    }

    private static CognitiveMetadata ResolveEnrichedMetadata(
        ThoughtAtom atom,
        DecomposedAtomDraft draft,
        EnrichAtomLlmResponse? response,
        string resolvedTitle)
    {
        CognitiveMetadata metadata = atom.Metadata;

        if (atom.Kind == AtomKind.Task)
        {
            string? microStep = FirstNonEmpty(response?.MicroStep, metadata.MicroStep);
            bool requiresMicroStep = metadata.ActivationFriction == ActivationFriction.High || draft.HasUnclearGoal;
            if (requiresMicroStep && string.IsNullOrWhiteSpace(microStep))
            {
                microStep = $"Poświęć 2 minuty na otwarcie potrzebnego pliku i zapisanie pierwszego kroku dla: {resolvedTitle}.";
            }

            if (!string.IsNullOrWhiteSpace(microStep))
            {
                metadata = metadata.WithMicroStep(microStep);
            }
        }
        else if (atom.Kind == AtomKind.Knowledge)
        {
            string? mnemonicCue = FirstNonEmpty(response?.MnemonicCue, metadata.MnemonicCue)
                ?? $"Skojarz '{resolvedTitle}' z jednym konkretnym przykładem z własnej praktyki.";
            metadata = metadata.WithMnemonicCue(mnemonicCue);
        }
        else if (!string.IsNullOrWhiteSpace(response?.MicroStep))
        {
            metadata = metadata.WithMicroStep(response.MicroStep);
        }

        return metadata;
    }

    private static MetaRuleProposalDraft BuildMetaRuleProposalDraft(
        ThoughtAtom atom,
        DecomposedAtomDraft draft,
        EnrichAtomLlmResponse? response)
    {
        string ruleName = FirstNonEmpty(response?.RuleName, draft.RuleName, atom.Title) ?? atom.Title;
        string trigger = FirstNonEmpty(response?.RuleTrigger, draft.RuleTrigger, $"Gdy pojawi się temat: {ruleName}")!;
        string instructions = FirstNonEmpty(response?.RuleInstructions, draft.RuleInstructions, atom.NormalizedContent)!;
        string changeSummary = FirstNonEmpty(response?.RuleChangeSummary, $"Propozycja reguły z myśli: {atom.Title}")!;

        return new MetaRuleProposalDraft(
            atom.Id,
            new RuleUpsertRequest(ruleName, trigger, instructions, changeSummary));
    }

    private static IReadOnlyList<string> MergeTags(IReadOnlyList<string> existing, IReadOnlyList<string>? extra)
    {
        if (extra is null || extra.Count == 0)
        {
            return existing;
        }

        return existing.Concat(extra).ToList();
    }

    private static string? FirstNonEmpty(params string?[] candidates)
    {
        foreach (string? value in candidates)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }
}
