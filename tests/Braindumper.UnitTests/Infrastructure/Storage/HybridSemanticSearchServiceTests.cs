using Braindumper.Application.Abstractions;
using Braindumper.Domain.Thoughts;
using Braindumper.Infrastructure.Persistence;

namespace Braindumper.UnitTests.Infrastructure.Storage;

public sealed class HybridSemanticSearchServiceTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 11, 0, 0, TimeSpan.Zero);

    private readonly TempSqliteDatabaseFixture _db = new();

    public Task InitializeAsync() => _db.InitializeAsync();

    public Task DisposeAsync() => _db.DisposeAsync();

    [Fact]
    public async Task SearchHybridAsync_WithoutEmbeddings_ShouldFallbackToPureFts5AndHandleDiacriticsAndPunctuation()
    {
        SqliteThoughtDumpRepository dumpRepo = new(_db.ConnectionFactory);
        SqliteThoughtAtomRepository atomRepo = new(_db.ConnectionFactory);
        HybridSemanticSearchService search = new(_db.ConnectionFactory);

        ThoughtDump dump = ThoughtDump.Create("Finanse i podatki", Now).Value;
        await dumpRepo.AddAsync(dump);

        ThoughtAtom financeAtom = ThoughtAtom.Create(
            dump.Id,
            AtomKind.Knowledge,
            "Przychód a dochód",
            "Przychód firmy przed odjęciem kosztów operacyjnych.",
            CognitiveMetadata.Neutral,
            Now,
            tags: ["finanse"]).Value;

        ThoughtAtom unrelatedAtom = ThoughtAtom.Create(
            dump.Id,
            AtomKind.Task,
            "Kupić karmę dla kota",
            "Zamówić karmę mokrą w sklepie zoologicznym.",
            CognitiveMetadata.Neutral,
            Now,
            tags: ["dom"]).Value;

        await atomRepo.UpsertAsync(financeAtom);
        await atomRepo.UpsertAsync(unrelatedAtom);

        // Query without Polish diacritics and with FTS5-unsafe punctuation
        IReadOnlyList<SemanticSearchMatch> results = await search.SearchHybridAsync(
            query: "przychod: koszt?! (firma)",
            queryEmbedding: null,
            topK: 5);

        SemanticSearchMatch match = Assert.Single(results);
        Assert.Equal(financeAtom.Id, match.AtomId);
        Assert.NotNull(match.LexicalScore);
        Assert.Null(match.VectorScore);
        Assert.True(match.CombinedScore > 0.0);

        // Also works when caller passes a queryEmbedding but atom_embeddings table is empty
        IReadOnlyList<SemanticSearchMatch> fallbackWithQueryVec = await search.SearchHybridAsync(
            query: "przychod",
            queryEmbedding: [1.0f, 0.0f, 0.0f],
            topK: 5);

        Assert.Single(fallbackWithQueryVec);
        Assert.Equal(financeAtom.Id, fallbackWithQueryVec[0].AtomId);
        Assert.Null(fallbackWithQueryVec[0].VectorScore);
    }

    [Fact]
    public async Task SearchHybridAsync_WithFts5AndEmbeddings_ShouldFuseRankingsViaRrfAndExcludeArchived()
    {
        SqliteThoughtDumpRepository dumpRepo = new(_db.ConnectionFactory);
        SqliteThoughtAtomRepository atomRepo = new(_db.ConnectionFactory);
        HybridSemanticSearchService search = new(_db.ConnectionFactory);

        ThoughtDump dump = ThoughtDump.Create("Zrzut wielotematyczny", Now).Value;
        await dumpRepo.AddAsync(dump);

        // Matches BOTH FTS5 ("faktura") AND cosine similarity ([1, 0, 0]) -> should rank #1
        ThoughtAtom bothSignals = ThoughtAtom.Create(
            dump.Id,
            AtomKind.Task,
            "Faktura za prąd",
            "Opłacić fakturę za energię elektryczną w banku.",
            CognitiveMetadata.Neutral,
            Now,
            tags: ["rachunki"]).Value;

        // Matches ONLY lexically ("faktura"), orthogonal embedding ([0, 1, 0])
        ThoughtAtom lexicalOnly = ThoughtAtom.Create(
            dump.Id,
            AtomKind.Task,
            "Faktura archiwalna z biura",
            "Sprawdzić fakturę z zeszłego roku w segregatorze.",
            CognitiveMetadata.Neutral,
            Now).Value;

        // Matches ONLY semantically (no word "faktura"), high cosine similarity ([0.98, 0.15, 0])
        ThoughtAtom semanticOnly = ThoughtAtom.Create(
            dump.Id,
            AtomKind.Knowledge,
            "Rozliczenie miesięcznych opłat",
            "Przelew za media i rachunki domowe.",
            CognitiveMetadata.Neutral,
            Now).Value;

        // Archived atom should never be returned even with exact match + identical vector
        ThoughtAtom archived = ThoughtAtom.Create(
            dump.Id,
            AtomKind.Task,
            "Faktura usunięta",
            "Faktura zarchiwizowana dawno temu.",
            CognitiveMetadata.Neutral,
            Now).Value;
        archived.Archive(Now.AddMinutes(1));

        await atomRepo.UpsertAsync(bothSignals);
        await atomRepo.UpsertAsync(lexicalOnly);
        await atomRepo.UpsertAsync(semanticOnly);
        await atomRepo.UpsertAsync(archived);

        await atomRepo.UpsertEmbeddingAsync(bothSignals.Id, [0.99f, 0.1f, 0.0f], "nomic-embed-text");
        await atomRepo.UpsertEmbeddingAsync(lexicalOnly.Id, [0.0f, 1.0f, 0.0f], "nomic-embed-text");
        await atomRepo.UpsertEmbeddingAsync(semanticOnly.Id, [0.98f, 0.15f, 0.0f], "nomic-embed-text");
        await atomRepo.UpsertEmbeddingAsync(archived.Id, [1.0f, 0.0f, 0.0f], "nomic-embed-text");

        IReadOnlyList<SemanticSearchMatch> results = await search.SearchHybridAsync(
            query: "faktura",
            queryEmbedding: [1.0f, 0.0f, 0.0f],
            topK: 5);

        Assert.Equal(3, results.Count);
        Assert.DoesNotContain(results, match => match.AtomId == archived.Id);

        Assert.Equal(bothSignals.Id, results[0].AtomId);
        Assert.NotNull(results[0].LexicalScore);
        Assert.NotNull(results[0].VectorScore);
        Assert.True(results[0].CombinedScore > results[1].CombinedScore);

        Assert.Contains(results, match => match.AtomId == semanticOnly.Id && match.VectorScore > 0.9);
        Assert.Contains(results, match => match.AtomId == lexicalOnly.Id && match.LexicalScore > 0.0);
    }
}
