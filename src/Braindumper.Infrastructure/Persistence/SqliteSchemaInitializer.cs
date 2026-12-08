using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Braindumper.Infrastructure.Persistence;

public sealed class SqliteSchemaInitializer
{
    private static readonly Action<ILogger, int, Exception?> LogSchemaInitialized =
        LoggerMessage.Define<int>(
            LogLevel.Information,
            new EventId(1001, nameof(SqliteSchemaInitializer)),
            "SQLite schema initialized idempotently ({StatementCount} DDL statements executed).");

    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly ILogger<SqliteSchemaInitializer> _logger;

    public SqliteSchemaInitializer(
        SqliteConnectionFactory connectionFactory,
        ILogger<SqliteSchemaInitializer>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        _connectionFactory = connectionFactory;
        _logger = logger ?? NullLogger<SqliteSchemaInitializer>.Instance;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        List<string> statements = SqliteSchemaSql.CoreStatements
            .Concat(SqliteSchemaAdaptationSql.Statements)
            .ToList();

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteTransaction transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        foreach (string sql in statements)
        {
            await using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        LogSchemaInitialized(_logger, statements.Count, null);
    }
}
