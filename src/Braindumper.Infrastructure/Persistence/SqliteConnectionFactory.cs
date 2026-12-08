using System.Globalization;
using Braindumper.Application.Options;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Braindumper.Infrastructure.Persistence;

public sealed class SqliteConnectionFactory
{
    private readonly string _connectionString;
    private readonly bool _enableWal;
    private readonly int _busyTimeoutMs;
    private readonly bool _isInMemory;

    public SqliteConnectionFactory(IOptions<DatabaseOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        DatabaseOptions settings = options.Value ?? throw new ArgumentException("DatabaseOptions cannot be null.", nameof(options));

        if (string.IsNullOrWhiteSpace(settings.ConnectionString))
        {
            throw new ArgumentException("Database connection string cannot be empty.", nameof(options));
        }

        SqliteConnectionStringBuilder builder = new(settings.ConnectionString);
        _connectionString = builder.ConnectionString;
        _enableWal = settings.EnableWal;
        _busyTimeoutMs = Math.Max(0, settings.BusyTimeoutMs);
        _isInMemory = IsMemoryDataSource(builder);

        EnsureDatabaseDirectoryExists(builder);
    }

    public async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        SqliteConnection connection = new(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await ConfigureConnectionAsync(connection, cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task ConfigureConnectionAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        string pragmaScript = BuildPragmaScript();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = pragmaScript;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private string BuildPragmaScript()
    {
        string basePragmas = string.Create(
            CultureInfo.InvariantCulture,
            $"PRAGMA foreign_keys = ON; PRAGMA busy_timeout = {_busyTimeoutMs};");

        if (_enableWal && !_isInMemory)
        {
            return $"{basePragmas} PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;";
        }

        return basePragmas;
    }

    private static bool IsMemoryDataSource(SqliteConnectionStringBuilder builder) =>
        builder.Mode == SqliteOpenMode.Memory
        || string.Equals(builder.DataSource, ":memory:", StringComparison.OrdinalIgnoreCase)
        || builder.DataSource.StartsWith("file::memory:", StringComparison.OrdinalIgnoreCase);

    private void EnsureDatabaseDirectoryExists(SqliteConnectionStringBuilder builder)
    {
        if (_isInMemory || string.IsNullOrWhiteSpace(builder.DataSource))
        {
            return;
        }

        string fullPath = Path.GetFullPath(builder.DataSource);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
