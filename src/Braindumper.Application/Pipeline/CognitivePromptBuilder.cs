using System.Globalization;
using System.Text;
using Braindumper.Application.Abstractions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Pipeline;

public static class CognitivePromptBuilder
{
    private const string DecomposeSchemaName = "thought_dump_decomposition";
    private const string EnrichSchemaName = "thought_atom_enrichment";
    private const string ActionPlanSchemaName = "external_action_plan";

    public static LlmCompletionRequest BuildDecomposeRequest(ThoughtDump dump)
    {
        ArgumentNullException.ThrowIfNull(dump);

        const string systemPrompt = """
            You are Braindumper's cognitive decomposition engine.
            Split a potentially multi-threaded thought dump into 1..N atomic thoughts.
            LANGUAGE AND STYLE: Write ALL user-visible text fields (title, content, microStep, mnemonicCue, ruleName, ruleTrigger, ruleInstructions, tags) EXCLUSIVELY in Polish, concisely and factually, without psychological commentary, coaching, or lecturing.
            NEVER strip emotional signals or executive friction. Preserve affective metadata on every atom.
            Allowed Kind values: Task, Knowledge, Idea, Problem, Reflection, Event, MetaRule.
            Allowed ActivationFriction values: Low, Medium, High.
            Allowed RequiredEnergy values: Overwhelmed, Low, Medium, High.
            Allowed Urgency values: None, Soon, Deadline.
            EmotionalValence must be in [-1.0, 1.0]; Arousal must be in [0.0, 1.0].
            Set hasUnclearGoal=true when a Task is vague, overwhelming, or lacks a clear first action.
            When the user states a preference or instruction about how the system should behave, classify it as MetaRule and include ruleName, ruleTrigger, ruleInstructions.
            Return ONLY JSON matching:
            {"atoms":[{"kind":"Task","title":"...","content":"...","tags":["..."],"emotionalValence":-0.6,"arousal":0.8,"activationFriction":"High","requiredEnergy":"Medium","urgency":"Deadline","dueAt":null,"microStep":null,"mnemonicCue":null,"hasUnclearGoal":true,"ruleName":null,"ruleTrigger":null,"ruleInstructions":null}]}
            """;

        StringBuilder userPrompt = new();
        userPrompt.Append("CapturedAt (UTC): ").AppendLine(dump.CapturedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        if (dump.OptionalSelfReportedState.HasValue)
        {
            userPrompt.Append("SelfReportedEnergy: ").AppendLine(dump.OptionalSelfReportedState.Value.ToString());
        }

        userPrompt.AppendLine("ThoughtDump:");
        userPrompt.AppendLine(dump.RawContent);

        return new LlmCompletionRequest(
            LlmStage.Decompose,
            systemPrompt,
            userPrompt.ToString(),
            DecomposeSchemaName,
            Temperature: 0.15f);
    }

    public static LlmCompletionRequest BuildEnrichRequest(DecomposedAtomDraft draft, PipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(context);

        string kindDirective = draft.Atom.Kind switch
        {
            AtomKind.Task => """
                For Task: tighten title and normalizedContent concisely and factually.
                If activationFriction is High or hasUnclearGoal is true, you MUST produce a concrete 2-minute microStep (e.g. "Otwórz folder X i utwórz szkic pliku").
                """,
            AtomKind.Knowledge => """
                For Knowledge: write a concise, clear note in normalizedContent AND a short mnemonicCue tailored to the topic.
                """,
            AtomKind.Reflection => """
                For Reflection: separate factual observations (observations) from felt emotions (emotions). Do NOT invent tasks or action items.
                """,
            AtomKind.MetaRule => """
                For MetaRule: extract a concise adaptation rule proposal with ruleName, ruleTrigger, ruleInstructions, and ruleChangeSummary. Do not assume it is already approved.
                """,
            _ => """
                Clarify title, normalizedContent, and concise tags while keeping the original meaning intact.
                """
        };

        string systemPrompt = $$"""
            You are Braindumper's cognitive enrichment engine.
            LANGUAGE AND STYLE: Write ALL user-visible text fields (title, normalizedContent, microStep, mnemonicCue, observations, emotions, ruleName, ruleTrigger, ruleInstructions, ruleChangeSummary, tags) EXCLUSIVELY in Polish, concisely and factually, without psychological commentary, coaching, or lecturing.
            {{kindDirective}}
            Return ONLY JSON matching:
            {"title":"...","normalizedContent":"...","microStep":null,"mnemonicCue":null,"observations":null,"emotions":null,"tags":["..."],"ruleName":null,"ruleTrigger":null,"ruleInstructions":null,"ruleChangeSummary":null}
            """;

        StringBuilder userPrompt = new();
        AppendProfileContext(userPrompt, context);
        userPrompt.AppendLine("Atom to enrich:");
        userPrompt.Append("Kind: ").AppendLine(draft.Atom.Kind.ToString());
        userPrompt.Append("Title: ").AppendLine(draft.Atom.Title);
        userPrompt.Append("Content: ").AppendLine(draft.Atom.NormalizedContent);
        userPrompt.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"Metadata: valence={draft.Atom.Metadata.EmotionalValence:F2}, arousal={draft.Atom.Metadata.Arousal:F2}, friction={draft.Atom.Metadata.ActivationFriction}, energy={draft.Atom.Metadata.RequiredEnergy}, urgency={draft.Atom.Metadata.Urgency}, unclearGoal={draft.HasUnclearGoal}"));
        userPrompt.AppendLine();

        return new LlmCompletionRequest(
            LlmStage.Enrich,
            systemPrompt,
            userPrompt.ToString(),
            EnrichSchemaName,
            Temperature: 0.25f);
    }

    public static LlmCompletionRequest BuildActionPlanRequest(
        ThoughtDump dump,
        IReadOnlyList<ThoughtAtom> actionableAtoms,
        PipelineContext context)
    {
        ArgumentNullException.ThrowIfNull(dump);
        ArgumentNullException.ThrowIfNull(actionableAtoms);
        ArgumentNullException.ThrowIfNull(context);

        const string systemPrompt = """
            You are Braindumper's Level 3b action planner.
            Inspect the thought atoms and propose ONLY clearly intended external actions.
            LANGUAGE AND STYLE: Write ALL user-visible text fields (humanSummary, reason, title, description, body) EXCLUSIVELY in Polish, concisely and factually, without psychological commentary, coaching, or lecturing.
            Allowed ActionType values: CreateCalendarEvent, SendNotification, CallWebhook, RunLocalScript.
            NEVER propose actions for Reflections or MetaRules. If no external action is clearly warranted, return {"actions":[]}.
            Payload schemas:
            - CreateCalendarEvent: {"title":"...","startUtc":"ISO-8601","durationMinutes":30,"description":"..."}
            - SendNotification: {"title":"...","body":"...","urgency":"low|normal|critical"}
            - CallWebhook: {"webhookName":"...","body":{}}
            - RunLocalScript: {"scriptName":"...","arguments":{}}
            Return ONLY JSON matching:
            {"actions":[{"actionType":"CreateCalendarEvent","atomIndex":0,"humanSummary":"...","reason":"...","payload":{}}]}
            """;

        StringBuilder userPrompt = new();
        AppendProfileContext(userPrompt, context);
        userPrompt.Append("ReferenceTimeUtc: ").AppendLine(dump.CapturedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        userPrompt.AppendLine("Actionable atoms:");

        for (int i = 0; i < actionableAtoms.Count; i++)
        {
            ThoughtAtom atom = actionableAtoms[i];
            userPrompt.Append(string.Create(CultureInfo.InvariantCulture, $"[{i}] ({atom.Kind}) {atom.Title}: {atom.NormalizedContent}"));
            if (atom.Metadata.DueAt.HasValue)
            {
                userPrompt.Append(" | DueAt: ").Append(atom.Metadata.DueAt.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            }

            userPrompt.AppendLine();
        }

        return new LlmCompletionRequest(
            LlmStage.ActionPlanning,
            systemPrompt,
            userPrompt.ToString(),
            ActionPlanSchemaName,
            Temperature: 0.1f);
    }

    private static void AppendProfileContext(StringBuilder builder, PipelineContext context)
    {
        CognitiveStateSnapshot state = context.Profile.CurrentState;
        builder.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"CurrentState: energy={state.EnergyLevel}, focusMode={state.FocusMode}, overload={state.OverloadScore:F2}"));
        builder.AppendLine();

        IReadOnlyList<AdaptationRule> rules = context.Profile.GetActiveRules();
        if (rules.Count > 0)
        {
            builder.AppendLine("Active explicit user rules:");
            foreach (AdaptationRule rule in rules)
            {
                builder.Append("- ").Append(rule.Name).Append(" (when: ").Append(rule.TriggerDescription).Append("): ").AppendLine(rule.Instructions);
            }
        }

        IReadOnlyList<BehavioralTrait> traits = context.Profile.GetEffectiveTraits();
        if (traits.Count > 0)
        {
            builder.AppendLine("Effective behavioral traits:");
            foreach (BehavioralTrait trait in traits)
            {
                builder.Append("- ").Append(trait.Key).Append(": ").AppendLine(trait.Value);
            }
        }

        if (context.RelatedNotes.Count > 0)
        {
            builder.AppendLine("Related notes in vault:");
            foreach (SemanticSearchMatch note in context.RelatedNotes)
            {
                builder.Append("- [[").Append(note.Title).Append("]]: ").AppendLine(note.Snippet);
            }
        }
    }
}
