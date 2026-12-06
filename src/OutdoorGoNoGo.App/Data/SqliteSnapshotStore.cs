using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data;

public sealed class SqliteSnapshotStore(string dbPath) : IDisposable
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
                CREATE TABLE IF NOT EXISTS snapshots (
                    spot_id TEXT NOT NULL,
                    target_hour TEXT NOT NULL,
                    payload TEXT NOT NULL,
                    fetched_at TEXT NOT NULL,
                    PRIMARY KEY (spot_id, target_hour)
                );
                CREATE INDEX IF NOT EXISTS idx_snapshots_spot_hour
                    ON snapshots (spot_id, target_hour DESC);
                """;
            await cmd.ExecuteNonQueryAsync(ct);
            _initialized = true;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task UpsertAsync(IEnumerable<ConditionSnapshot> snapshots, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await _writeGate.WaitAsync(ct);
        try
        {
            await using var conn = await OpenConnectionAsync(ct);
            await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText =
                """
                INSERT INTO snapshots (spot_id, target_hour, payload, fetched_at)
                VALUES ($spotId, $targetHour, $payload, $fetchedAt)
                ON CONFLICT(spot_id, target_hour) DO UPDATE SET
                    payload = excluded.payload,
                    fetched_at = excluded.fetched_at;
                """;

            var pSpotId = cmd.Parameters.Add("$spotId", SqliteType.Text);
            var pTargetHour = cmd.Parameters.Add("$targetHour", SqliteType.Text);
            var pPayload = cmd.Parameters.Add("$payload", SqliteType.Text);
            var pFetchedAt = cmd.Parameters.Add("$fetchedAt", SqliteType.Text);

            foreach (var snapshot in snapshots)
            {
                pSpotId.Value = snapshot.SpotId;
                pTargetHour.Value = FormatHourKey(snapshot.TargetTime);
                pPayload.Value = JsonSerializer.Serialize(snapshot, AppJsonContext.Default.ConditionSnapshot);
                pFetchedAt.Value = snapshot.FetchedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task<ConditionSnapshot?> GetAsync(string spotId, DateTimeOffset targetHour, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            """
            SELECT payload
            FROM snapshots
            WHERE spot_id = $spotId AND target_hour <= $targetHour
            ORDER BY target_hour DESC
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$spotId", spotId);
        cmd.Parameters.AddWithValue("$targetHour", FormatHourKey(targetHour));

        var result = await cmd.ExecuteScalarAsync(ct);
        if (result is not string payload)
        {
            return null;
        }

        return JsonSerializer.Deserialize(payload, AppJsonContext.Default.ConditionSnapshot);
    }

    public async Task<IReadOnlyList<ConditionSnapshot>> GetRangeAsync(
        string spotId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            """
            SELECT payload
            FROM snapshots
            WHERE spot_id = $spotId AND target_hour >= $fromHour AND target_hour <= $toHour
            ORDER BY target_hour ASC;
            """;
        cmd.Parameters.AddWithValue("$spotId", spotId);
        cmd.Parameters.AddWithValue("$fromHour", FormatHourKey(fromUtc));
        cmd.Parameters.AddWithValue("$toHour", FormatHourKey(toUtc));

        List<ConditionSnapshot> list = [];
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var payload = reader.GetString(0);
            var item = JsonSerializer.Deserialize(payload, AppJsonContext.Default.ConditionSnapshot);
            if (item is not null)
            {
                list.Add(item);
            }
        }

        return list;
    }

    public async Task<bool> HasAnyAsync(CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = await OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM snapshots LIMIT 1;";
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is not null;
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

    private static string FormatHourKey(DateTimeOffset dt)
    {
        var utc = dt.UtcDateTime;
        var truncated = new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, DateTimeKind.Utc);
        return truncated.ToString("yyyy-MM-ddTHH:00:00Z", CultureInfo.InvariantCulture);
    }
}
