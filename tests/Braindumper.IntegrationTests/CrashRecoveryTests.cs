using System.Net;
using System.Net.Http.Json;
using Braindumper.Application.Contracts;
using Braindumper.Application.Options;
using Braindumper.Domain.Thoughts;
using Braindumper.Infrastructure.Persistence;
using Braindumper.IntegrationTests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Braindumper.IntegrationTests;

public sealed class CrashRecoveryTests
{
    [Fact]
    public async Task HostStartup_RecoversPreExistingQueuedDumpFromSqliteWal()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "braindumper-recovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            string dbPath = Path.Combine(tempRoot, "braindumper.db");
            Guid preExistingDumpId = await SeedQueuedDumpBeforeHostStartAsync(dbPath);

            using BraindumperApiFactory factory = new(existingRootDirectory: tempRoot);
            using HttpClient client = factory.CreateClient();

            DumpStatusResponse? recovered = await IntegrationTestHelpers.WaitForDumpProcessedAsync(
                client,
                preExistingDumpId,
                TimeSpan.FromSeconds(10));

            Assert.NotNull(recovered);
            Assert.Equal(DumpStatus.Processed, recovered.Status);
            Assert.NotNull(recovered.ProcessedAt);
            Assert.Single(recovered.Atoms);
            Assert.Equal("Odtworzony zrzut po restarcie", recovered.Atoms[0].Title);

            string? vaultRelPath = recovered.Atoms[0].VaultRelativePath;
            Assert.False(string.IsNullOrWhiteSpace(vaultRelPath));
            Assert.True(File.Exists(Path.Combine(factory.VaultRootPath, vaultRelPath!)));

            HttpResponseMessage noteResp = await client.GetAsync($"/api/vault/notes/{vaultRelPath}");
            Assert.Equal(HttpStatusCode.OK, noteResp.StatusCode);
            VaultNoteResponse? note = await noteResp.Content.ReadFromJsonAsync<VaultNoteResponse>(
                IntegrationTestHelpers.JsonOptions);
            Assert.NotNull(note);
            Assert.Contains("Odtworzony zrzut po restarcie", note.Content, StringComparison.Ordinal);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(tempRoot))
            {
                try
                {
                    Directory.Delete(tempRoot, recursive: true);
                }
                catch (IOException)
                {
                    // Best-effort cleanup of temp directory.
                }
            }
        }
    }

    private static async Task<Guid> SeedQueuedDumpBeforeHostStartAsync(string dbPath)
    {
        IOptions<DatabaseOptions> dbOptions = Options.Create(new DatabaseOptions
        {
            ConnectionString = $"Data Source={dbPath}",
            EnableWal = true,
            BusyTimeoutMs = 5000
        });

        SqliteConnectionFactory connectionFactory = new(dbOptions);
        SqliteSchemaInitializer initializer = new(connectionFactory);
        await initializer.InitializeAsync();

        SqliteThoughtDumpRepository dumpRepository = new(connectionFactory);
        ThoughtDump queuedDump = ThoughtDump.Create(
            rawContent: "CRASH_RECOVERY: Zrzut zapisany w SQLite WAL przed awaria procesu.",
            capturedAt: DateTimeOffset.UtcNow.AddMinutes(-5),
            sourceChannel: "pwa",
            clientGeneratedId: "crash-recovery-client-1").Value;

        Assert.True((await dumpRepository.AddAsync(queuedDump)).IsSuccess);
        SqliteConnection.ClearAllPools();
        return queuedDump.Id;
    }
}
