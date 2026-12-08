using Braindumper.Application.Options;
using Braindumper.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Braindumper.UnitTests.Infrastructure.Storage;

internal sealed class TempSqliteDatabaseFixture : IAsyncLifetime
{
    private readonly string _tempDirectory;

    public TempSqliteDatabaseFixture()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"braindumper-sqlite-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
        DatabasePath = Path.Combine(_tempDirectory, "test.db");

        DatabaseOptions options = new()
        {
            ConnectionString = $"Data Source={DatabasePath}",
            EnableWal = true,
            BusyTimeoutMs = 5000
        };

        ConnectionFactory = new SqliteConnectionFactory(Options.Create(options));
        SchemaInitializer = new SqliteSchemaInitializer(ConnectionFactory);
    }

    public string DatabasePath { get; }

    public SqliteConnectionFactory ConnectionFactory { get; }

    public SqliteSchemaInitializer SchemaInitializer { get; }

    public async Task InitializeAsync()
    {
        await SchemaInitializer.InitializeAsync();
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }

        return Task.CompletedTask;
    }
}
