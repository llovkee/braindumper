using System.Globalization;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Actions;
using Braindumper.Application.Adaptation;
using Braindumper.Application.Contracts;
using Braindumper.Application.Pipeline;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Braindumper.Infrastructure.Persistence;
using Braindumper.UnitTests.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using NSubstitute;

namespace Braindumper.UnitTests.Application;

public sealed class CognitivePipelineSqliteTests : IAsyncLifetime
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 8, 10, 30, 0, TimeSpan.Zero);

    private readonly TempSqliteDatabaseFixture _db = new();

    public Task InitializeAsync() => _db.InitializeAsync();

    public Task DisposeAsync() => _db.DisposeAsync();

    [Fact]
    public async Task MetaRuleAtom_WithRealSqliteForeignKeys_ShouldPersistAtomFirstAndSaveProposalWithSourceAtomId()
    {
        await AssertForeignKeysEnabledAsync();

        IClock clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(FixedNow);

        SqliteThoughtDumpRepository dumpRepository = new(_db.ConnectionFactory);
        SqliteThoughtAtomRepository atomRepository = new(_db.ConnectionFactory, clock);
        SqliteActionProposalRepository proposalRepository = new(_db.ConnectionFactory);
        SqliteUserProfileRepository profileRepository = new(_db.ConnectionFactory);
        HybridSemanticSearchService semanticSearch = new(_db.ConnectionFactory);

        ILlmGateway llmGateway = CreateMetaRuleLlmGateway();
        IVaultFileSystem vault = CreateMockVault(FixedNow);
        IRealtimeEventPublisher eventPublisher = Substitute.For<IRealtimeEventPublisher>();
        IActionExecutionService executionService = Substitute.For<IActionExecutionService>();

        RuleManagementService ruleManagementService = new(
            profileRepository,
            proposalRepository,
            vault,
            eventPublisher,
            clock);
        AutonomyPolicyEngine autonomyPolicyEngine = new(
            profileRepository,
            proposalRepository,
            executionService,
            eventPublisher,
            clock);

        CognitivePipeline pipeline = new(
            dumpRepository,
            profileRepository,
            semanticSearch,
            llmGateway,
            new CognitiveStateEstimator(),
            eventPublisher,
            new AtomDecompositionStep(llmGateway, clock),
            new AtomEnrichmentStep(llmGateway, clock),
            new AtomPersistenceStep(vault, atomRepository, llmGateway, clock),
            new ActionPlanningStep(llmGateway, autonomyPolicyEngine, ruleManagementService),
            clock);

        ThoughtDump dump = ThoughtDump.Create(
            "Od teraz wszystkie notatki ze spotkan zapisuj w folderze spotkania i dodawaj krotkie podsumowanie.",
            FixedNow,
            sourceChannel: "pwa").Value;
        Assert.True((await dumpRepository.AddAsync(dump)).IsSuccess);

        Result<PipelineRunResult> runResult = await pipeline.ProcessDumpAsync(dump.Id);

        Assert.True(runResult.IsSuccess);
        Assert.Single(runResult.Value.Atoms);
        Assert.Single(runResult.Value.Proposals);

        ThoughtAtom persistedAtom = runResult.Value.Atoms[0];
        ThoughtAtom? atomFromDb = await atomRepository.GetByIdAsync(persistedAtom.Id);
        Assert.NotNull(atomFromDb);
        Assert.Equal(AtomKind.MetaRule, atomFromDb.Kind);

        IReadOnlyList<ActionProposal> proposalsFromDb = await proposalRepository.GetByAtomIdAsync(persistedAtom.Id);
        Assert.Single(proposalsFromDb);

        ActionProposal savedProposal = proposalsFromDb[0];
        Assert.Equal(persistedAtom.Id, savedProposal.SourceAtomId);
        Assert.Equal(ActionType.UpsertAdaptationRule, savedProposal.ActionType);
        Assert.Equal(ActionProposalStatus.PendingApproval, savedProposal.Status);
        Assert.False(string.IsNullOrWhiteSpace(savedProposal.DiffPreview));
        Assert.Contains("+ Folder spotkan", savedProposal.DiffPreview, StringComparison.Ordinal);

        UserProfile profile = await profileRepository.GetProfileAsync();
        Assert.Empty(profile.ExplicitRules);

        await eventPublisher.Received(1).PublishAsync(
            Arg.Is<RealtimeEvent>(e => e.EventType == SseEventTypes.ActionProposed),
            Arg.Any<CancellationToken>());
        await eventPublisher.Received(1).PublishAsync(
            Arg.Is<RealtimeEvent>(e => e.EventType == SseEventTypes.DumpProcessed),
            Arg.Any<CancellationToken>());
    }

    private async Task AssertForeignKeysEnabledAsync()
    {
        await using SqliteConnection connection = await _db.ConnectionFactory.OpenConnectionAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys;";
        long fkEnabled = Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        Assert.Equal(1L, fkEnabled);
    }

    private static ILlmGateway CreateMetaRuleLlmGateway()
    {
        ILlmGateway llmGateway = Substitute.For<ILlmGateway>();
        llmGateway.GenerateEmbeddingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result<float[]>.Success([0.1f, 0.2f, 0.3f]));

        llmGateway.CompleteStructuredJsonAsync<DecomposeLlmResponse>(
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

        llmGateway.CompleteStructuredJsonAsync<EnrichAtomLlmResponse>(
                Arg.Is<LlmCompletionRequest>(r => r.Stage == LlmStage.Enrich),
                Arg.Any<CancellationToken>())
            .Returns(Result<EnrichAtomLlmResponse>.Success(new EnrichAtomLlmResponse(
                RuleName: "Folder spotkan",
                RuleTrigger: "Gdy zrzut dotyczy spotkania lub rozmowy",
                RuleInstructions: "Umiesc notatke w spotkania/ i dodaj 3-punktowe podsumowanie.",
                RuleChangeSummary: "Nowa regula organizacji spotkan")));

        return llmGateway;
    }

    private static IVaultFileSystem CreateMockVault(DateTimeOffset now)
    {
        IVaultFileSystem vault = Substitute.For<IVaultFileSystem>();
        vault.WriteNoteAtomicAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(call => Result<VaultNote>.Success(
                new VaultNote(call.ArgAt<string>(0), call.ArgAt<string>(1), "hash-meta-rule", now)));
        return vault;
    }
}
