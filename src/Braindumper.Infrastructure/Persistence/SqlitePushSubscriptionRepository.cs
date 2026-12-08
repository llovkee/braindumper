using Braindumper.Application.Abstractions;
using Braindumper.Domain.Common;
using Microsoft.Data.Sqlite;

namespace Braindumper.Infrastructure.Persistence;

public sealed class SqlitePushSubscriptionRepository : IPushSubscriptionRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqlitePushSubscriptionRepository(SqliteConnectionFactory connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        _connectionFactory = connectionFactory;
    }

    public async Task<Result<PushSubscriptionRecord>> UpsertAsync(
        PushSubscriptionRecord subscription,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        if (string.IsNullOrWhiteSpace(subscription.Endpoint)
            || string.IsNullOrWhiteSpace(subscription.P256dh)
            || string.IsNullOrWhiteSpace(subscription.Auth))
        {
            return Result<PushSubscriptionRecord>.Failure(
                Error.Validation("push_subscription.invalid", "Push subscription requires endpoint, p256dh, and auth."));
        }

        string normalizedEndpoint = subscription.Endpoint.Trim();
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand upsertCommand = connection.CreateCommand();
        upsertCommand.CommandText = """
            INSERT INTO push_subscriptions (id, endpoint, p256dh, auth, user_agent, created_at)
            VALUES (@id, @endpoint, @p256dh, @auth, @userAgent, @createdAt)
            ON CONFLICT(endpoint) DO UPDATE SET
                p256dh = excluded.p256dh,
                auth = excluded.auth,
                user_agent = excluded.user_agent;
            """;

        upsertCommand.Parameters.AddWithValue("@id", SqliteValueConverter.FormatGuid(subscription.Id));
        upsertCommand.Parameters.AddWithValue("@endpoint", normalizedEndpoint);
        upsertCommand.Parameters.AddWithValue("@p256dh", subscription.P256dh.Trim());
        upsertCommand.Parameters.AddWithValue("@auth", subscription.Auth.Trim());
        upsertCommand.Parameters.AddWithValue("@userAgent", SqliteValueConverter.ToDbValue(subscription.UserAgent?.Trim()));
        upsertCommand.Parameters.AddWithValue("@createdAt", SqliteValueConverter.FormatTimestamp(subscription.CreatedAt));

        await upsertCommand.ExecuteNonQueryAsync(cancellationToken);

        PushSubscriptionRecord? stored = await GetByEndpointAsync(connection, normalizedEndpoint, cancellationToken);
        return stored is not null
            ? Result<PushSubscriptionRecord>.Success(stored)
            : Result<PushSubscriptionRecord>.Failure(
                Error.Unexpected("push_subscription.persist_failed", "Failed to read back persisted push subscription."));
    }

    public async Task<IReadOnlyList<PushSubscriptionRecord>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, endpoint, p256dh, auth, user_agent, created_at
            FROM push_subscriptions
            ORDER BY created_at DESC;
            """;

        List<PushSubscriptionRecord> records = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            records.Add(ReadRecord(reader));
        }

        return records;
    }

    public async Task<Result> DeleteByEndpointAsync(string endpoint, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return Result.Failure(
                Error.Validation("push_subscription.empty_endpoint", "Push subscription endpoint cannot be empty."));
        }

        await using SqliteConnection connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "DELETE FROM push_subscriptions WHERE endpoint = @endpoint;";
        command.Parameters.AddWithValue("@endpoint", endpoint.Trim());

        await command.ExecuteNonQueryAsync(cancellationToken);
        return Result.Success();
    }

    private static async Task<PushSubscriptionRecord?> GetByEndpointAsync(
        SqliteConnection connection,
        string endpoint,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, endpoint, p256dh, auth, user_agent, created_at
            FROM push_subscriptions
            WHERE endpoint = @endpoint
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@endpoint", endpoint);

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadRecord(reader) : null;
    }

    private static PushSubscriptionRecord ReadRecord(SqliteDataReader reader) =>
        new(
            Id: SqliteValueConverter.ParseGuid(reader.GetString(0)),
            Endpoint: reader.GetString(1),
            P256dh: reader.GetString(2),
            Auth: reader.GetString(3),
            UserAgent: SqliteValueConverter.GetNullableString(reader, 4),
            CreatedAt: SqliteValueConverter.ParseTimestamp(reader.GetString(5)));
}
