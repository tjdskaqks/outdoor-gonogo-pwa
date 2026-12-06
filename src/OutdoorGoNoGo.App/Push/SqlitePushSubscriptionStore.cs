using System.Globalization;
using Microsoft.Data.Sqlite;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Push;

public sealed class SqlitePushSubscriptionStore(string dbPath) : IDisposable
{
    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = dbPath,
        Mode = SqliteOpenMode.ReadWriteCreate
    }.ToString();

    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private volatile bool _initialized;

    public string DbPath { get; } = dbPath;

    public async Task EnsureInitializedAsync(CancellationToken ct = default)
    {
        if (_initialized)
        {
            return;
        }

        await _writeGate.WaitAsync(ct);
        try
        {
            if (_initialized)
            {
                return;
            }

            var dir = Path.GetDirectoryName(DbPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            await using var conn = await OpenConnectionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText =
                """
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = NORMAL;
                PRAGMA busy_timeout = 5000;
                CREATE TABLE IF NOT EXISTS push_subscriptions (
                    endpoint TEXT PRIMARY KEY,
                    p256dh TEXT NOT NULL,
                    auth TEXT NOT NULL,
                    spot_id TEXT NOT NULL,
                    activity TEXT NOT NULL,
                    last_verdict TEXT NULL,
                    created_at TEXT NOT NULL
                );
                """;
            await cmd.ExecuteNonQueryAsync(ct);
            _initialized = true;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task SaveAsync(PushSubscriptionRecord subscription, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await _writeGate.WaitAsync(ct);
        try
        {
            await using var conn = await OpenConnectionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText =
                """
                INSERT INTO push_subscriptions (endpoint, p256dh, auth, spot_id, activity, last_verdict, created_at)
                VALUES ($endpoint, $p256dh, $auth, $spotId, $activity, $lastVerdict, $createdAt)
                ON CONFLICT(endpoint) DO UPDATE SET
                    p256dh = excluded.p256dh,
                    auth = excluded.auth,
                    spot_id = excluded.spot_id,
                    activity = excluded.activity,
                    last_verdict = excluded.last_verdict;
                """;
            cmd.Parameters.AddWithValue("$endpoint", subscription.Endpoint);
            cmd.Parameters.AddWithValue("$p256dh", subscription.P256dh);
            cmd.Parameters.AddWithValue("$auth", subscription.Auth);
            cmd.Parameters.AddWithValue("$spotId", subscription.SpotId);
            cmd.Parameters.AddWithValue("$activity", Labels.ToActivitySlug(subscription.Activity));
            cmd.Parameters.AddWithValue("$lastVerdict", subscription.LastVerdict is { } v ? v.ToString() : DBNull.Value);
            cmd.Parameters.AddWithValue("$createdAt", subscription.CreatedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task DeleteByEndpointAsync(string endpoint, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await _writeGate.WaitAsync(ct);
        try
        {
            await using var conn = await OpenConnectionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM push_subscriptions WHERE endpoint = $endpoint;";
            cmd.Parameters.AddWithValue("$endpoint", endpoint);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task UpdateLastVerdictAsync(string endpoint, Verdict verdict, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await _writeGate.WaitAsync(ct);
        try
        {
            await using var conn = await OpenConnectionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE push_subscriptions SET last_verdict = $verdict WHERE endpoint = $endpoint;";
            cmd.Parameters.AddWithValue("$verdict", verdict.ToString());
            cmd.Parameters.AddWithValue("$endpoint", endpoint);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task<IReadOnlyList<PushSubscriptionRecord>> GetAllAsync(CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            """
            SELECT endpoint, p256dh, auth, spot_id, activity, last_verdict, created_at
            FROM push_subscriptions;
            """;

        List<PushSubscriptionRecord> results = [];
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var activitySlug = reader.GetString(4);
            if (!Labels.TryParseActivity(activitySlug, out var activity))
            {
                activity = Activity.Hiking;
            }

            Verdict? lastVerdict = null;
            if (!reader.IsDBNull(5) && Enum.TryParse<Verdict>(reader.GetString(5), ignoreCase: true, out var parsedVerdict))
            {
                lastVerdict = parsedVerdict;
            }

            var createdAt = DateTimeOffset.Parse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            results.Add(new PushSubscriptionRecord(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                activity,
                lastVerdict,
                createdAt));
        }

        return results;
    }

    public void Dispose()
    {
        _writeGate.Dispose();
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken ct)
    {
        var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        return conn;
    }
}
