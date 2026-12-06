using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace OutdoorGoNoGo.App.Push;

public sealed record VapidKeyPair(string PublicKey, string PrivateKey, string Subject);

/// <summary>
/// VAPID(ECDSA P-256) 키 쌍을 설정에서 읽거나, 미설정 시 자동 생성해 SQLite에 영구 저장합니다.
/// 사용자가 별도의 VAPID 키를 수동 생성·입력할 필요가 없습니다.
/// </summary>
public sealed class SqliteVapidKeyStore(string dbPath, IConfiguration configuration) : IDisposable
{
    private const string PublicKeyName = "vapid_public_key";
    private const string PrivateKeyName = "vapid_private_key";

    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = dbPath,
        Mode = SqliteOpenMode.ReadWriteCreate
    }.ToString();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private VapidKeyPair? _cached;

    public string DbPath { get; } = dbPath;

    public async Task<VapidKeyPair> GetOrCreateAsync(CancellationToken ct = default)
    {
        if (_cached is { } hit)
        {
            return hit;
        }

        var subject = configuration["Vapid:Subject"];
        if (string.IsNullOrWhiteSpace(subject))
        {
            subject = "mailto:admin@outdoor-gonogo.local";
        }

        var cfgPublic = configuration["Vapid:PublicKey"];
        var cfgPrivate = configuration["Vapid:PrivateKey"];
        if (!string.IsNullOrWhiteSpace(cfgPublic) && !string.IsNullOrWhiteSpace(cfgPrivate))
        {
            var configured = new VapidKeyPair(cfgPublic, cfgPrivate, subject);
            _cached = configured;
            return configured;
        }

        await _gate.WaitAsync(ct);
        try
        {
            if (_cached is { } hitAfterWait)
            {
                return hitAfterWait;
            }

            var dir = Path.GetDirectoryName(DbPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(ct);

            await using (var initCmd = conn.CreateCommand())
            {
                initCmd.CommandText =
                    """
                    PRAGMA journal_mode = WAL;
                    PRAGMA synchronous = NORMAL;
                    PRAGMA busy_timeout = 5000;
                    CREATE TABLE IF NOT EXISTS app_secrets (
                        key TEXT PRIMARY KEY,
                        value TEXT NOT NULL,
                        created_at TEXT NOT NULL
                    );
                    """;
                await initCmd.ExecuteNonQueryAsync(ct);
            }

            var existingPublic = await ReadSecretAsync(conn, PublicKeyName, ct);
            var existingPrivate = await ReadSecretAsync(conn, PrivateKeyName, ct);
            if (!string.IsNullOrWhiteSpace(existingPublic) && !string.IsNullOrWhiteSpace(existingPrivate))
            {
                var loaded = new VapidKeyPair(existingPublic, existingPrivate, subject);
                _cached = loaded;
                return loaded;
            }

            var generated = GenerateP256KeyPair(subject);
            var nowStr = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

            await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);
            await WriteSecretAsync(conn, tx, PublicKeyName, generated.PublicKey, nowStr, ct);
            await WriteSecretAsync(conn, tx, PrivateKeyName, generated.PrivateKey, nowStr, ct);
            await tx.CommitAsync(ct);

            _cached = generated;
            return generated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
    }

    private static VapidKeyPair GenerateP256KeyPair(string subject)
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdsa.ExportParameters(includePrivateParameters: true);

        var uncompressedPublic = new byte[65];
        uncompressedPublic[0] = 0x04;
        CopyLeftPadded32(p.Q.X!, uncompressedPublic.AsSpan(1, 32));
        CopyLeftPadded32(p.Q.Y!, uncompressedPublic.AsSpan(33, 32));

        var privateKey = new byte[32];
        CopyLeftPadded32(p.D!, privateKey.AsSpan(0, 32));

        return new VapidKeyPair(ToBase64Url(uncompressedPublic), ToBase64Url(privateKey), subject);
    }

    private static void CopyLeftPadded32(byte[] source, Span<byte> destination)
    {
        if (source.Length >= 32)
        {
            source.AsSpan(source.Length - 32, 32).CopyTo(destination);
        }
        else
        {
            source.AsSpan().CopyTo(destination[(32 - source.Length)..]);
        }
    }

    private static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static async Task<string?> ReadSecretAsync(SqliteConnection conn, string key, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM app_secrets WHERE key = $key LIMIT 1;";
        cmd.Parameters.AddWithValue("$key", key);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    private static async Task WriteSecretAsync(
        SqliteConnection conn,
        SqliteTransaction tx,
        string key,
        string value,
        string createdAt,
        CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText =
            """
            INSERT INTO app_secrets (key, value, created_at)
            VALUES ($key, $value, $createdAt)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$value", value);
        cmd.Parameters.AddWithValue("$createdAt", createdAt);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
