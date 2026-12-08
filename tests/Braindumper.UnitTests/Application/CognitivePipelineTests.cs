using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Adaptation;
using Braindumper.Application.Contracts;
using Braindumper.Application.Pipeline;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using NSubstitute;

namespace Braindumper.UnitTests.Application;

public sealed class CognitivePipelineTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 8, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task MultitaskingDrop_ShouldProduceThreeEnrichedAtomsAndPreserveAffectiveMetadata()
    {
        PipelineTestHarness harness = new(FixedNow);

        ThoughtDump dump = ThoughtDump.Create(
            "Musze ogarnac te przekleta fakture VAT do piatku, paralizuje mnie to. Kupic mleko. Roznica miedzy przychodem a dochodem: dochod to przychod minus koszty.",
            FixedNow,
            sourceChannel: "pwa").Value;

        harness.DumpRepository.GetByIdAsync(dump.Id, Arg.Any<CancellationToken>()).Returns(dump);

        Guid relatedAtomId = Guid.NewGuid();
        harness.SemanticSearch
            .SearchHybridAsync(Arg.Any<string>(), Arg.Any<float[]?>(), 5, Arg.Any<CancellationToken>())
            .Returns([new SemanticSearchMatch(relatedAtomId, "Ksiegowosc Q4", "Faktury i rozliczenia", "knowledge/ksiegowosc.md", 0.85, 0.8, 0.9)]);

        harness.LlmGateway
            .CompleteStructuredJsonAsync<DecomposeLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Decompose),
                Arg.Any<CancellationToken>())
            .Returns(Result<DecomposeLlmResponse>.Success(new DecomposeLlmResponse(
            [
                new DecomposedAtomDto(
                    Kind: "Task",
                    Title: "Wystawic fakture VAT",
                    Content: "Wystawic fakture VAT do piatku mimo silnego stresu.",
                    Tags: ["finanse", "faktury"],
                    EmotionalValence: -0.8,
                    Arousal: 0.85,
                    ActivationFriction: "High",
                    RequiredEnergy: "Medium",
                    Urgency: "Deadline",
                    DueAt: FixedNow.AddDays(3),
                    HasUnclearGoal: true),
                new DecomposedAtomDto(
                    Kind: "Task",
                    Title: "Kupic mleko",
                    Content: "Kupic mleko w sklepie po drodze.",
                    Tags: ["zakupy"],
                    EmotionalValence: 0.0,
                    Arousal: 0.2,
                    ActivationFriction: "Low",
                    RequiredEnergy: "Low",
                    Urgency: "None"),
                new DecomposedAtomDto(
                    Kind: "Knowledge",
                    Title: "Przychod vs Dochod",
                    Content: "Dochod to przychod pomniejszony o koszty uzyskania przychodu.",
                    Tags: ["finanse", "ekonomia"],
                    EmotionalValence: 0.3,
                    Arousal: 0.4,
                    ActivationFriction: "Low",
                    RequiredEnergy: "Low",
                    Urgency: "None")
            ])));

        harness.LlmGateway
            .CompleteStructuredJsonAsync<EnrichAtomLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Enrich && r.UserPrompt.Contains("Wystawic fakture VAT", StringComparison.Ordinal)),
                Arg.Any<CancellationToken>())
            .Returns(Result<EnrichAtomLlmResponse>.Success(new EnrichAtomLlmResponse(
                Title: "Faktura VAT",
                NormalizedContent: "Przygotuj i wyslij fakture VAT do piatku.",
                MicroStep: "Otworz szablon faktury z zeszlego miesiaca i zmien tylko numer i date.")));

        harness.LlmGateway
            .CompleteStructuredJsonAsync<EnrichAtomLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Enrich && r.UserPrompt.Contains("Kupic mleko", StringComparison.Ordinal)),
                Arg.Any<CancellationToken>())
            .Returns(Result<EnrichAtomLlmResponse>.Success(new EnrichAtomLlmResponse(
                Title: "Kupic mleko",
                NormalizedContent: "Kupic mleko podczas najblizszych zakupow.")));

        harness.LlmGateway
            .CompleteStructuredJsonAsync<EnrichAtomLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Enrich && r.UserPrompt.Contains("Przychod vs Dochod", StringComparison.Ordinal)),
                Arg.Any<CancellationToken>())
            .Returns(Result<EnrichAtomLlmResponse>.Success(new EnrichAtomLlmResponse(
                Title: "Przychod a dochod",
                NormalizedContent: "Przychod to calosc wplywow; dochod to przychod minus koszty.",
                MnemonicCue: "PRZY-chod PRZY-plywa caly, DO-chod DO-staje sie do kieszeni po kosztach.")));

        harness.LlmGateway
            .CompleteStructuredJsonAsync<ActionPlanLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.ActionPlanning),
                Arg.Any<CancellationToken>())
            .Returns(Result<ActionPlanLlmResponse>.Success(new ActionPlanLlmResponse([])));

        Result<PipelineRunResult> runResult = await harness.Pipeline.ProcessDumpAsync(dump.Id);

        Assert.True(runResult.IsSuccess);
        Assert.Equal(3, runResult.Value.Atoms.Count);
        Assert.Equal(DumpStatus.Processed, dump.Status);

        ThoughtAtom invoiceAtom = runResult.Value.Atoms[0];
        Assert.Equal(AtomKind.Task, invoiceAtom.Kind);
        Assert.Equal(-0.8, invoiceAtom.Metadata.EmotionalValence);
        Assert.Equal(0.85, invoiceAtom.Metadata.Arousal);
        Assert.Equal(ActivationFriction.High, invoiceAtom.Metadata.ActivationFriction);
        Assert.True(invoiceAtom.Metadata.IsOverwhelmSignal);
        Assert.Equal(UrgencyLevel.Deadline, invoiceAtom.Metadata.Urgency);
        Assert.Equal(FixedNow.AddDays(3), invoiceAtom.Metadata.DueAt);
        Assert.False(string.IsNullOrWhiteSpace(invoiceAtom.Metadata.MicroStep));
        Assert.Contains("szablon faktury", invoiceAtom.Metadata.MicroStep, StringComparison.OrdinalIgnoreCase);

        ThoughtAtom milkAtom = runResult.Value.Atoms[1];
        Assert.Equal(AtomKind.Task, milkAtom.Kind);
        Assert.Equal(ActivationFriction.Low, milkAtom.Metadata.ActivationFriction);
        Assert.NotNull(milkAtom.VaultLocation);

        ThoughtAtom knowledgeAtom = runResult.Value.Atoms[2];
        Assert.Equal(AtomKind.Knowledge, knowledgeAtom.Kind);
        Assert.False(string.IsNullOrWhiteSpace(knowledgeAtom.Metadata.MnemonicCue));
        Assert.NotNull(knowledgeAtom.SpacedRepetition);
        Assert.Equal(SpacedRepetitionState.DefaultEaseFactor, knowledgeAtom.SpacedRepetition.EaseFactor);
        Assert.Equal(FixedNow.AddDays(1), knowledgeAtom.SpacedRepetition.NextReviewAt);

        await harness.Vault.Received(3).WriteNoteAtomicAsync(
            Arg.Any<string>(),
            Arg.Is<string>(md => md.Contains("[[Ksiegowosc Q4]]", StringComparison.Ordinal)),
            null,
            Arg.Any<CancellationToken>());
        await harness.AtomRepository.Received(3).UpsertAsync(Arg.Any<ThoughtAtom>(), Arg.Any<CancellationToken>());
        await harness.AtomRepository.Received(3).AddLinksAsync(
            Arg.Is<IReadOnlyList<AtomLink>>(links => links.Count == 1 && links[0].TargetAtomId == relatedAtomId),
            Arg.Any<CancellationToken>());
        await harness.AtomRepository.Received(3).UpsertEmbeddingAsync(
            Arg.Any<Guid>(),
            Arg.Any<float[]>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
        await harness.EventPublisher.Received(1).PublishAsync(
            Arg.Is<RealtimeEvent>(e => e.EventType == SseEventTypes.DumpProcessed),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MetaRuleAtom_ShouldCreatePendingApprovalWithDiffWithoutDirectRuleMutation()
    {
        PipelineTestHarness harness = new(FixedNow, useRealRuleService: true);

        ThoughtDump dump = ThoughtDump.Create(
            "Od teraz wszystkie notatki ze spotkan zapisuj w folderze spotkania i dodawaj krotkie podsumowanie.",
            FixedNow).Value;
        harness.DumpRepository.GetByIdAsync(dump.Id, Arg.Any<CancellationToken>()).Returns(dump);

        harness.LlmGateway
            .CompleteStructuredJsonAsync<DecomposeLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Decompose),
                Arg.Any<CancellationToken>())
            .Returns(Result<DecomposeLlmResponse>.Success(new DecomposeLlmResponse(
            [
                new DecomposedAtomDto(
                    Kind: "MetaRule",
                    Title: "Notatki ze spotkan",
                    Content: "Zapisuj notatki ze spotkan w folderze spotkania/ z krotkim podsumowaniem.",
                    EmotionalValence: 0.1,
                    Arousal: 0.3,
                    ActivationFriction: "Low",
                    RequiredEnergy: "Low",
                    RuleName: "Folder spotkan",
                    RuleTrigger: "Gdy notatka dotyczy spotkania",
                    RuleInstructions: "Zapisuj w folderze spotkania/ i dodaj podsumowanie.")
            ])));

        harness.LlmGateway
            .CompleteStructuredJsonAsync<EnrichAtomLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Enrich),
                Arg.Any<CancellationToken>())
            .Returns(Result<EnrichAtomLlmResponse>.Success(new EnrichAtomLlmResponse(
                RuleName: "Folder spotkan",
                RuleTrigger: "Gdy zrzut dotyczy spotkania lub rozmowy",
                RuleInstructions: "Umiesc notatke w spotkania/ i dodaj 3-punktowe podsumowanie.",
                RuleChangeSummary: "Nowa regula organizacji spotkan")));

        Result<PipelineRunResult> runResult = await harness.Pipeline.ProcessDumpAsync(dump.Id);

        Assert.True(runResult.IsSuccess);
        Assert.Single(runResult.Value.Proposals);

        ActionProposal proposal = runResult.Value.Proposals[0];
        Assert.Equal(ActionType.UpsertAdaptationRule, proposal.ActionType);
        Assert.Equal(ActionProposalStatus.PendingApproval, proposal.Status);
        Assert.False(string.IsNullOrWhiteSpace(proposal.DiffPreview));
        Assert.Contains("+ Folder spotkan", proposal.DiffPreview, StringComparison.Ordinal);

        await harness.ProfileRepository.DidNotReceive().SaveRuleWithVersionAsync(
            Arg.Any<AdaptationRule>(),
            Arg.Any<AdaptationRuleVersion>(),
            Arg.Any<CancellationToken>());
        await harness.ProposalRepository.Received(1).AddAsync(
            Arg.Is<ActionProposal>(p => p.ActionType == ActionType.UpsertAdaptationRule && p.Status == ActionProposalStatus.PendingApproval),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReflectionAtom_ShouldSeparateObservationsFromEmotionsAndWriteJournalOnly()
    {
        PipelineTestHarness harness = new(FixedNow);

        ThoughtDump dump = ThoughtDump.Create(
            "Dzis na spotkaniu nikt nie odniosl sie do mojego pomyslu i poczulem sie zignorowany.",
            FixedNow).Value;
        harness.DumpRepository.GetByIdAsync(dump.Id, Arg.Any<CancellationToken>()).Returns(dump);

        harness.LlmGateway
            .CompleteStructuredJsonAsync<DecomposeLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Decompose),
                Arg.Any<CancellationToken>())
            .Returns(Result<DecomposeLlmResponse>.Success(new DecomposeLlmResponse(
            [
                new DecomposedAtomDto(
                    Kind: "Reflection",
                    Title: "Reakcja po spotkaniu",
                    Content: "Pomysl nie dostal odpowiedzi na spotkaniu; poczucie bycia zignorowanym.",
                    EmotionalValence: -0.6,
                    Arousal: 0.65,
                    ActivationFriction: "Low",
                    RequiredEnergy: "Low")
            ])));

        harness.LlmGateway
            .CompleteStructuredJsonAsync<EnrichAtomLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Enrich),
                Arg.Any<CancellationToken>())
            .Returns(Result<EnrichAtomLlmResponse>.Success(new EnrichAtomLlmResponse(
                Title: "Spotkanie zespolowe — refleksja",
                Observations: "Podczas spotkania pomysl nie wywolal dyskusji.",
                Emotions: "Poczucie zignorowania i lekkie przygnebienie.")));

        Result<PipelineRunResult> runResult = await harness.Pipeline.ProcessDumpAsync(dump.Id);

        Assert.True(runResult.IsSuccess);
        Assert.Single(runResult.Value.Atoms);
        Assert.Empty(runResult.Value.Proposals);

        ThoughtAtom reflection = runResult.Value.Atoms[0];
        Assert.Equal(AtomKind.Reflection, reflection.Kind);
        Assert.Contains("### Obserwacje", reflection.NormalizedContent, StringComparison.Ordinal);
        Assert.Contains("### Emocje", reflection.NormalizedContent, StringComparison.Ordinal);

        await harness.Vault.Received(1).AppendToNoteAtomicAsync(
            "journal/2026-12-08.md",
            Arg.Is<string>(s => s.Contains("### Obserwacje", StringComparison.Ordinal)),
            Arg.Any<CancellationToken>());
        await harness.LlmGateway.DidNotReceive().CompleteStructuredJsonAsync<ActionPlanLlmResponse>(
            Arg.Any<LlmCompletionRequest>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExternalActionIntent_ShouldBeRoutedThroughAutonomyPolicyEngine()
    {
        PipelineTestHarness harness = new(FixedNow);

        ThoughtDump dump = ThoughtDump.Create("Dentysta jutro o 14:00, wpisz w kalendarz.", FixedNow).Value;
        harness.DumpRepository.GetByIdAsync(dump.Id, Arg.Any<CancellationToken>()).Returns(dump);

        harness.LlmGateway
            .CompleteStructuredJsonAsync<DecomposeLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Decompose),
                Arg.Any<CancellationToken>())
            .Returns(Result<DecomposeLlmResponse>.Success(new DecomposeLlmResponse(
            [
                new DecomposedAtomDto(
                    Kind: "Event",
                    Title: "Wizyta u dentysty",
                    Content: "Dentysta jutro o 14:00.",
                    Urgency: "Deadline",
                    DueAt: FixedNow.AddDays(1).AddHours(3.5))
            ])));

        harness.LlmGateway
            .CompleteStructuredJsonAsync<EnrichAtomLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Enrich),
                Arg.Any<CancellationToken>())
            .Returns(Result<EnrichAtomLlmResponse>.Success(new EnrichAtomLlmResponse()));

        using JsonDocument payloadDoc = JsonDocument.Parse("{\"title\":\"Dentysta\",\"startUtc\":\"2026-12-09T14:00:00Z\",\"durationMinutes\":45}");
        harness.LlmGateway
            .CompleteStructuredJsonAsync<ActionPlanLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.ActionPlanning),
                Arg.Any<CancellationToken>())
            .Returns(Result<ActionPlanLlmResponse>.Success(new ActionPlanLlmResponse(
            [
                new PlannedActionDto(
                    ActionType: "CreateCalendarEvent",
                    AtomIndex: 0,
                    HumanSummary: "Dodaj wizyte u dentysty do kalendarza",
                    Reason: "Wykryto konkretny termin wizyty.",
                    Payload: payloadDoc.RootElement.Clone())
            ])));

        ActionProposal pending = ActionProposal.Create(
            ActionType.CreateCalendarEvent,
            AutonomyLevel.RequireApproval,
            "{\"title\":\"Dentysta\"}",
            "Dodaj wizyte u dentysty do kalendarza",
            "Wykryto konkretny termin wizyty.",
            FixedNow).Value;

        harness.AutonomyPolicyEngine
            .ProposeAsync(
                ActionType.CreateCalendarEvent,
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<Guid?>(),
                null,
                Arg.Any<CancellationToken>())
            .Returns(Result<ActionProposal>.Success(pending));

        Result<PipelineRunResult> runResult = await harness.Pipeline.ProcessDumpAsync(dump.Id);

        Assert.True(runResult.IsSuccess);
        Assert.Single(runResult.Value.Proposals);
        Assert.Equal(ActionProposalStatus.PendingApproval, runResult.Value.Proposals[0].Status);
        await harness.AutonomyPolicyEngine.Received(1).ProposeAsync(
            ActionType.CreateCalendarEvent,
            Arg.Is<string>(json => json.Contains("Dentysta", StringComparison.Ordinal)),
            Arg.Any<string>(),
            Arg.Any<string>(),
            runResult.Value.Atoms[0].Id,
            null,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MetaRuleAtom_WhenPersistenceStepFails_ShouldNotCreateProposalOrEmitActionProposedEvent()
    {
        PipelineTestHarness harness = new(FixedNow, useRealRuleService: true);

        ThoughtDump dump = ThoughtDump.Create(
            "Od teraz wszystkie notatki ze spotkan zapisuj w folderze spotkania.",
            FixedNow).Value;
        harness.DumpRepository.GetByIdAsync(dump.Id, Arg.Any<CancellationToken>()).Returns(dump);
        harness.AtomRepository.UpsertAsync(Arg.Any<ThoughtAtom>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure(Error.Unexpected("db.write_failed", "Simulated persistence failure.")));

        harness.LlmGateway
            .CompleteStructuredJsonAsync<DecomposeLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Decompose),
                Arg.Any<CancellationToken>())
            .Returns(Result<DecomposeLlmResponse>.Success(new DecomposeLlmResponse(
            [
                new DecomposedAtomDto(
                    Kind: "MetaRule",
                    Title: "Folder spotkan",
                    Content: "Zapisuj notatki ze spotkan w folderze spotkania/.",
                    RuleName: "Folder spotkan",
                    RuleTrigger: "Gdy notatka dotyczy spotkania",
                    RuleInstructions: "Zapisuj w spotkania/.")
            ])));

        harness.LlmGateway
            .CompleteStructuredJsonAsync<EnrichAtomLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Enrich),
                Arg.Any<CancellationToken>())
            .Returns(Result<EnrichAtomLlmResponse>.Success(new EnrichAtomLlmResponse(
                RuleName: "Folder spotkan",
                RuleTrigger: "Gdy zrzut dotyczy spotkania",
                RuleInstructions: "Umiesc notatke w spotkania/.",
                RuleChangeSummary: "Nowa regula spotkan")));

        Result<PipelineRunResult> runResult = await harness.Pipeline.ProcessDumpAsync(dump.Id);

        Assert.True(runResult.IsFailure);
        Assert.Equal("db.write_failed", runResult.Error.Code);
        Assert.Equal(DumpStatus.Failed, dump.Status);

        await harness.ProposalRepository.DidNotReceive().AddAsync(
            Arg.Any<ActionProposal>(),
            Arg.Any<CancellationToken>());
        await harness.EventPublisher.DidNotReceive().PublishAsync(
            Arg.Is<RealtimeEvent>(e => e.EventType == SseEventTypes.ActionProposed),
            Arg.Any<CancellationToken>());
        await harness.EventPublisher.Received(1).PublishAsync(
            Arg.Is<RealtimeEvent>(e => e.EventType == SseEventTypes.DumpFailed),
            Arg.Any<CancellationToken>());
    }

    private sealed class PipelineTestHarness
    {
        public PipelineTestHarness(DateTimeOffset now, bool useRealRuleService = false)
        {
            Clock = Substitute.For<IClock>();
            Clock.UtcNow.Returns(now);

            DumpRepository = Substitute.For<IThoughtDumpRepository>();
            DumpRepository.UpdateAsync(Arg.Any<ThoughtDump>(), Arg.Any<CancellationToken>())
                .Returns(Result.Success());

            AtomRepository = Substitute.For<IThoughtAtomRepository>();
            AtomRepository.UpsertAsync(Arg.Any<ThoughtAtom>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
            AtomRepository.AddLinksAsync(Arg.Any<IReadOnlyList<AtomLink>>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
            AtomRepository.UpsertEmbeddingAsync(Arg.Any<Guid>(), Arg.Any<float[]>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

            ProfileRepository = Substitute.For<IUserProfileRepository>();
            ProfileRepository.GetProfileAsync(Arg.Any<CancellationToken>())
                .Returns(new UserProfile([], [], CognitiveStateSnapshot.Default(now), []));
            ProfileRepository.GetAutonomyPolicyAsync(Arg.Any<ActionType>(), Arg.Any<CancellationToken>())
                .Returns(call => AutonomyPolicy.CreateDefault(call.Arg<ActionType>(), now));
            ProfileRepository.GetRecentEventsAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns([]);
            ProfileRepository.AppendEventAsync(Arg.Any<BehavioralEvent>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
            ProfileRepository.SaveCurrentStateAsync(Arg.Any<CognitiveStateSnapshot>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

            ProposalRepository = Substitute.For<IActionProposalRepository>();
            ProposalRepository.AddAsync(Arg.Any<ActionProposal>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

            SemanticSearch = Substitute.For<ISemanticSearchService>();
            SemanticSearch.SearchHybridAsync(Arg.Any<string>(), Arg.Any<float[]?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns([]);

            LlmGateway = Substitute.For<ILlmGateway>();
            LlmGateway.GenerateEmbeddingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(Result<float[]>.Success([0.1f, 0.2f, 0.3f]));

            Vault = Substitute.For<IVaultFileSystem>();
            Vault.WriteNoteAtomicAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
                .Returns(call => Result<VaultNote>.Success(new VaultNote(call.ArgAt<string>(0), call.ArgAt<string>(1), "hash-1", now)));
            Vault.AppendToNoteAtomicAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => Result<VaultNote>.Success(new VaultNote(call.ArgAt<string>(0), call.ArgAt<string>(1), "hash-journal", now)));

            EventPublisher = Substitute.For<IRealtimeEventPublisher>();
            AutonomyPolicyEngine = Substitute.For<IAutonomyPolicyEngine>();

            RuleManagementService = useRealRuleService
                ? new RuleManagementService(ProfileRepository, ProposalRepository, Vault, EventPublisher, Clock)
                : Substitute.For<IRuleManagementService>();

            AtomDecompositionStep decompositionStep = new(LlmGateway, Clock);
            AtomEnrichmentStep enrichmentStep = new(LlmGateway, Clock);
            AtomPersistenceStep persistenceStep = new(Vault, AtomRepository, LlmGateway, Clock);
            ActionPlanningStep actionPlanningStep = new(LlmGateway, AutonomyPolicyEngine, RuleManagementService);

            Pipeline = new CognitivePipeline(
                DumpRepository,
                ProfileRepository,
                SemanticSearch,
                LlmGateway,
                new CognitiveStateEstimator(),
                EventPublisher,
                decompositionStep,
                enrichmentStep,
                persistenceStep,
                actionPlanningStep,
                Clock);
        }

        public IClock Clock { get; }
        public IThoughtDumpRepository DumpRepository { get; }
        public IThoughtAtomRepository AtomRepository { get; }
        public IUserProfileRepository ProfileRepository { get; }
        public IActionProposalRepository ProposalRepository { get; }
        public ISemanticSearchService SemanticSearch { get; }
        public ILlmGateway LlmGateway { get; }
        public IVaultFileSystem Vault { get; }
        public IRealtimeEventPublisher EventPublisher { get; }
        public IAutonomyPolicyEngine AutonomyPolicyEngine { get; }
        public IRuleManagementService RuleManagementService { get; }
        public CognitivePipeline Pipeline { get; }
    }
}
