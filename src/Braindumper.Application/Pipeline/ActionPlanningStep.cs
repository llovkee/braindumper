using Braindumper.Application.Abstractions;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Braindumper.Application.Pipeline;

public sealed class ActionPlanningStep
{
    private readonly ILlmGateway _llmGateway;
    private readonly IAutonomyPolicyEngine _autonomyPolicyEngine;
    private readonly IRuleManagementService _ruleManagementService;
    private readonly ILogger<ActionPlanningStep> _logger;

    public ActionPlanningStep(
        ILlmGateway llmGateway,
        IAutonomyPolicyEngine autonomyPolicyEngine,
        IRuleManagementService ruleManagementService,
        ILogger<ActionPlanningStep>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(llmGateway);
        ArgumentNullException.ThrowIfNull(autonomyPolicyEngine);
        ArgumentNullException.ThrowIfNull(ruleManagementService);

        _llmGateway = llmGateway;
        _autonomyPolicyEngine = autonomyPolicyEngine;
        _ruleManagementService = ruleManagementService;
        _logger = logger ?? NullLogger<ActionPlanningStep>.Instance;
    }

    public async Task<IReadOnlyList<ActionProposal>> ExecuteAsync(
        ThoughtDump dump,
        IReadOnlyList<ThoughtAtom> atoms,
        IReadOnlyList<MetaRuleProposalDraft> metaRuleDrafts,
        PipelineContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dump);
        ArgumentNullException.ThrowIfNull(atoms);
        ArgumentNullException.ThrowIfNull(metaRuleDrafts);
        ArgumentNullException.ThrowIfNull(context);

        List<ActionProposal> proposals = await ProposeMetaRulesAsync(metaRuleDrafts, cancellationToken);
        IReadOnlyList<ActionProposal> externalProposals = await PlanExternalActionsAsync(
            dump,
            atoms,
            context,
            cancellationToken);
        proposals.AddRange(externalProposals);
        return proposals;
    }

    private async Task<List<ActionProposal>> ProposeMetaRulesAsync(
        IReadOnlyList<MetaRuleProposalDraft> metaRuleDrafts,
        CancellationToken cancellationToken)
    {
        List<ActionProposal> proposals = [];
        foreach (MetaRuleProposalDraft draft in metaRuleDrafts)
        {
            Result<ActionProposal> proposed = await _ruleManagementService.ProposeUpsertAsync(
                draft.Request,
                draft.SourceAtomId,
                cancellationToken);

            if (proposed.IsSuccess)
            {
                proposals.Add(proposed.Value);
            }
            else
            {
                PipelineLog.ActionProposalSkipped(
                    _logger,
                    ActionType.UpsertAdaptationRule,
                    draft.SourceAtomId,
                    proposed.Error.Code);
            }
        }

        return proposals;
    }

    private async Task<IReadOnlyList<ActionProposal>> PlanExternalActionsAsync(
        ThoughtDump dump,
        IReadOnlyList<ThoughtAtom> atoms,
        PipelineContext context,
        CancellationToken cancellationToken)
    {
        List<ThoughtAtom> actionableAtoms = atoms
            .Where(atom => atom.Kind is not (AtomKind.Reflection or AtomKind.MetaRule))
            .ToList();

        if (actionableAtoms.Count == 0)
        {
            return [];
        }

        LlmCompletionRequest request = CognitivePromptBuilder.BuildActionPlanRequest(dump, actionableAtoms, context);
        Result<ActionPlanLlmResponse> planResult = await _llmGateway.CompleteStructuredJsonAsync<ActionPlanLlmResponse>(
            request,
            cancellationToken);

        if (planResult.IsFailure)
        {
            PipelineLog.ActionPlanningSkipped(_logger, dump.Id, planResult.Error.Code);
            return [];
        }

        return await ProposePlannedActionsAsync(planResult.Value.Actions, actionableAtoms, cancellationToken);
    }

    private async Task<IReadOnlyList<ActionProposal>> ProposePlannedActionsAsync(
        IReadOnlyList<PlannedActionDto>? actions,
        IReadOnlyList<ThoughtAtom> actionableAtoms,
        CancellationToken cancellationToken)
    {
        if (actions is null || actions.Count == 0)
        {
            return [];
        }

        List<ActionProposal> proposals = [];
        foreach (PlannedActionDto action in actions)
        {
            if (!TryParseExternalActionType(action.ActionType, out ActionType actionType))
            {
                continue;
            }

            Guid? sourceAtomId = ResolveSourceAtomId(action.AtomIndex, actionableAtoms);
            string payloadJson = action.Payload.HasValue ? action.Payload.Value.GetRawText() : "{}";
            string summary = string.IsNullOrWhiteSpace(action.HumanSummary)
                ? $"Proposed action: {actionType}"
                : action.HumanSummary.Trim();
            string reason = string.IsNullOrWhiteSpace(action.Reason)
                ? "Detected external intent from thought dump."
                : action.Reason.Trim();

            Result<ActionProposal> proposed = await _autonomyPolicyEngine.ProposeAsync(
                actionType,
                payloadJson,
                summary,
                reason,
                sourceAtomId,
                diffPreview: null,
                cancellationToken);

            if (proposed.IsSuccess)
            {
                proposals.Add(proposed.Value);
            }
            else
            {
                PipelineLog.ActionProposalSkipped(_logger, actionType, sourceAtomId, proposed.Error.Code);
            }
        }

        return proposals;
    }

    private static bool TryParseExternalActionType(string? raw, out ActionType actionType)
    {
        if (Enum.TryParse(raw?.Trim(), ignoreCase: true, out actionType)
            && actionType != ActionType.UpsertAdaptationRule)
        {
            return true;
        }

        actionType = default;
        return false;
    }

    private static Guid? ResolveSourceAtomId(int? atomIndex, IReadOnlyList<ThoughtAtom> actionableAtoms)
    {
        if (atomIndex.HasValue && atomIndex.Value >= 0 && atomIndex.Value < actionableAtoms.Count)
        {
            return actionableAtoms[atomIndex.Value].Id;
        }

        return actionableAtoms.Count == 1 ? actionableAtoms[0].Id : null;
    }
}
