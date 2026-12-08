using Braindumper.Application.Abstractions;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Braindumper.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Braindumper.UnitTests.Infrastructure.Storage;

public sealed class SqliteWalQueueAndRepositoriesTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private readonly TempSqliteDatabaseFixture _db = new();

    public Task InitializeAsync() => _db.InitializeAsync();

    public Task DisposeAsync() => _db.DisposeAsync();

    [Fact]
    public async Task SchemaInitializer_ShouldEnableWalForeignKeysAndBeIdempotent()
    {
        await _db.SchemaInitializer.InitializeAsync();

        await using SqliteConnection connection = await _db.ConnectionFactory.OpenConnectionAsync();

        await using SqliteCommand walCmd = connection.CreateCommand();
        walCmd.CommandText = "PRAGMA journal_mode;";
        string? journalMode = (string?)await walCmd.ExecuteScalarAsync();

        await using SqliteCommand fkCmd = connection.CreateCommand();
        fkCmd.CommandText = "PRAGMA foreign_keys;";
        long fkEnabled = (long)(await fkCmd.ExecuteScalarAsync() ?? 0L);

        Assert.Equal("wal", journalMode, ignoreCase: true);
        Assert.Equal(1L, fkEnabled);
    }

    [Fact]
    public async Task ThoughtDumpRepository_ShouldEnforceClientGeneratedIdIdempotency()
    {
        SqliteThoughtDumpRepository repo = new(_db.ConnectionFactory);

        ThoughtDump first = ThoughtDump.Create("Pierwszy zrzut", Now, "pwa", EnergyLevel.Low, "offline-key-42").Value;
        ThoughtDump duplicate = ThoughtDump.Create("Duplikat z innym ID", Now.AddSeconds(5), "pwa", EnergyLevel.High, "offline-key-42").Value;

        Result<ThoughtDump> firstResult = await repo.AddAsync(first);
        Result<ThoughtDump> secondResult = await repo.AddAsync(duplicate);
        IReadOnlyList<ThoughtDump> recent = await repo.GetRecentAsync(10);

        Assert.True(firstResult.IsSuccess);
        Assert.True(secondResult.IsSuccess);
        Assert.Equal(first.Id, secondResult.Value.Id);
        Assert.Equal("Pierwszy zrzut", secondResult.Value.RawContent);
        Assert.Single(recent);
    }

    [Fact]
    public async Task ThoughtDumpRepository_GetPendingForRecovery_ShouldResetProcessingToQueuedAndPreserveOthers()
    {
        SqliteThoughtDumpRepository repo = new(_db.ConnectionFactory);

        ThoughtDump crashedInFlight = ThoughtDump.Create("Zrzut przerwany podczas przetwarzania", Now.AddMinutes(-10)).Value;
        crashedInFlight.MarkProcessing();

        ThoughtDump queued = ThoughtDump.Create("Zrzut oczekujacy", Now.AddMinutes(-5)).Value;

        ThoughtDump processed = ThoughtDump.Create("Zrzut przetworzony", Now.AddMinutes(-20)).Value;
        processed.MarkProcessed(Now.AddMinutes(-19));

        ThoughtDump failed = ThoughtDump.Create("Zrzut bledny", Now.AddMinutes(-15)).Value;
        failed.MarkFailed("Timeout LLM");

        await repo.AddAsync(crashedInFlight);
        await repo.AddAsync(queued);
        await repo.AddAsync(processed);
        await repo.AddAsync(failed);

        IReadOnlyList<ThoughtDump> recovered = await repo.GetPendingForRecoveryAsync();

        Assert.Equal(2, recovered.Count);
        Assert.Equal(crashedInFlight.Id, recovered[0].Id);
        Assert.Equal(DumpStatus.Queued, recovered[0].Status);
        Assert.Equal(queued.Id, recovered[1].Id);
        Assert.Equal(DumpStatus.Queued, recovered[1].Status);

        ThoughtDump? reloadedCrashed = await repo.GetByIdAsync(crashedInFlight.Id);
        Assert.NotNull(reloadedCrashed);
        Assert.Equal(DumpStatus.Queued, reloadedCrashed.Status);

        int processedCount = await repo.CountProcessedSinceAsync(Now.AddHours(-1));
        Assert.Equal(1, processedCount);
    }

    [Fact]
    public async Task ThoughtAtomRepository_ShouldPreserveMetadataSpacedRepetitionLinksAndEmbeddingsOnUpsert()
    {
        SqliteThoughtDumpRepository dumpRepo = new(_db.ConnectionFactory);
        SqliteThoughtAtomRepository atomRepo = new(_db.ConnectionFactory);

        ThoughtDump dump = ThoughtDump.Create("Notatka o finansach", Now).Value;
        await dumpRepo.AddAsync(dump);

        CognitiveMetadata meta = CognitiveMetadata.Create(
            -0.55,
            0.8,
            ActivationFriction.High,
            EnergyLevel.Low,
            UrgencyLevel.Deadline,
            dueAt: Now.AddDays(1),
            microStep: "Otworz arkusz",
            mnemonicCue: "Przychod vs dochod").Value;

        VaultLocation vaultLoc = VaultLocation.Create("knowledge/finanse.md", "atom:1", "abc123").Value;
        ThoughtAtom knowledge = ThoughtAtom.Create(
            dump.Id,
            AtomKind.Knowledge,
            "Przychod vs dochod",
            "Przychod to sprzedaz, dochod to zysk po kosztach.",
            meta,
            Now,
            tags: ["finanse", "ekonomia"],
            vaultLocation: vaultLoc).Value;

        ThoughtAtom relatedTask = ThoughtAtom.Create(
            dump.Id,
            AtomKind.Task,
            "Sprawdzic PIT",
            "Zweryfikowac deklaracje podatkowa.",
            CognitiveMetadata.Neutral,
            Now).Value;

        Assert.True((await atomRepo.UpsertAsync(knowledge)).IsSuccess);
        Assert.True((await atomRepo.UpsertAsync(relatedTask)).IsSuccess);
        Assert.True((await atomRepo.UpsertEmbeddingAsync(knowledge.Id, [0.5f, 0.5f], "nomic-embed-text")).IsSuccess);

        AtomLink link = AtomLink.Create(knowledge.Id, relatedTask.Id, AtomLinkType.RelatesTo, 0.85, Now).Value;
        Assert.True((await atomRepo.AddLinksAsync([link])).IsSuccess);

        // Update atom via UpsertAsync and ensure child links survive ON CONFLICT DO UPDATE
        knowledge.Defer(Now.AddHours(1));
        Assert.True((await atomRepo.UpsertAsync(knowledge)).IsSuccess);

        ThoughtAtom? loaded = await atomRepo.GetByIdAsync(knowledge.Id);
        Assert.NotNull(loaded);
        Assert.Equal(-0.55, loaded.Metadata.EmotionalValence);
        Assert.Equal(0.8, loaded.Metadata.Arousal);
        Assert.Equal(ActivationFriction.High, loaded.Metadata.ActivationFriction);
        Assert.Equal("Otworz arkusz", loaded.Metadata.MicroStep);
        Assert.Equal("Przychod vs dochod", loaded.Metadata.MnemonicCue);
        Assert.Equal(1, loaded.DeferCount);
        Assert.NotNull(loaded.SpacedRepetition);
        Assert.Equal("knowledge/finanse.md", loaded.VaultLocation?.RelativePath);

        IReadOnlyList<AtomLink> links = await atomRepo.GetLinksForAtomAsync(knowledge.Id);
        Assert.Single(links);

        // Reactivate knowledge atom and test GetDueForReviewAsync
        knowledge.Reactivate(Now.AddHours(2));
        await atomRepo.UpsertAsync(knowledge);
        IReadOnlyList<ThoughtAtom> due = await atomRepo.GetDueForReviewAsync(Now.AddDays(2));
        Assert.Single(due);
        Assert.Equal(knowledge.Id, due[0].Id);
    }

    [Fact]
    public async Task ActionProposalAndPushRepositories_ShouldRoundTripStateTransitions()
    {
        SqliteActionProposalRepository proposalRepo = new(_db.ConnectionFactory);
        SqlitePushSubscriptionRepository pushRepo = new(_db.ConnectionFactory);

        ActionProposal proposal = ActionProposal.Create(
            ActionType.CreateCalendarEvent,
            AutonomyLevel.RequireApproval,
            "{\"title\":\"Dentysta\"}",
            "Utworz wydarzenie Dentysta",
            "Wykryto date wizyty",
            Now,
            diffPreview: "+ EVENT Dentysta").Value;

        Assert.True((await proposalRepo.AddAsync(proposal)).IsSuccess);
        Assert.Single(await proposalRepo.GetByStatusAsync(ActionProposalStatus.PendingApproval));

        proposal.Approve(Now.AddMinutes(1));
        proposal.MarkExecuted("{\"icsPath\":\".system/calendar/dentysta.ics\"}", Now.AddMinutes(2));
        Assert.True((await proposalRepo.UpdateAsync(proposal)).IsSuccess);

        ActionProposal? loadedProposal = await proposalRepo.GetByIdAsync(proposal.Id);
        Assert.NotNull(loadedProposal);
        Assert.Equal(ActionProposalStatus.Executed, loadedProposal.Status);

        PushSubscriptionRecord sub = new(Guid.NewGuid(), "https://push.example/sub/1", "p256-a", "auth-a", "Firefox", Now);
        Result<PushSubscriptionRecord> firstSub = await pushRepo.UpsertAsync(sub);
        Result<PushSubscriptionRecord> updatedSub = await pushRepo.UpsertAsync(sub with { Id = Guid.NewGuid(), Auth = "auth-b" });

        Assert.True(firstSub.IsSuccess);
        Assert.True(updatedSub.IsSuccess);
        Assert.Equal(firstSub.Value.Id, updatedSub.Value.Id);
        Assert.Equal("auth-b", updatedSub.Value.Auth);
        Assert.Single(await pushRepo.GetAllAsync());

        Assert.True((await pushRepo.DeleteByEndpointAsync(sub.Endpoint)).IsSuccess);
        Assert.Empty(await pushRepo.GetAllAsync());
    }
}
