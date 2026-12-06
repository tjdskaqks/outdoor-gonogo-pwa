using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OutdoorGoNoGo.App.Data;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.Tests;

public sealed class SnapshotStoreAndCollectorTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"outdoor-test-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        TryDelete(_dbPath);
        TryDelete(_dbPath + "-wal");
        TryDelete(_dbPath + "-shm");
    }

    private static void TryDelete(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task SqliteSnapshotStore_UpsertAndGet_ReturnsExactOrNearestPastSnapshot_WithWalMode()
    {
        var store = new SqliteSnapshotStore(_dbPath);
        await store.EnsureInitializedAsync();
        Assert.False(await store.HasAnyAsync());

        var h09 = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero); // 09:00 KST
        var h12 = h09.AddHours(3);
        var snap09 = new ConditionSnapshot("seoul-bukhansan", h09, h09, 4.2, null, 0.0, 18.0, 40, 16.5, false, h09.AddHours(10));
        var snap12 = new ConditionSnapshot("seoul-bukhansan", h12, h09, 9.5, null, 2.0, 22.0, 50, 21.0, false, h09.AddHours(10));

        await store.UpsertAsync([snap09, snap12]);
        Assert.True(await store.HasAnyAsync());

        // Exact hit
        var exact = await store.GetAsync("seoul-bukhansan", h12);
        Assert.NotNull(exact);
        Assert.Equal(9.5, exact.WindMs);

        // Missing exact hour -> falls back to nearest past snapshot (h09)
        var fallback = await store.GetAsync("seoul-bukhansan", h09.AddHours(2));
        Assert.NotNull(fallback);
        Assert.Equal(4.2, fallback.WindMs);

        // Upsert overwrites existing key
        var updated12 = snap12 with { WindMs = 11.2 };
        await store.UpsertAsync([updated12]);
        var afterUpdate = await store.GetAsync("seoul-bukhansan", h12);
        Assert.NotNull(afterUpdate);
        Assert.Equal(11.2, afterUpdate.WindMs);

        // Verify WAL mode enabled
        await using var conn = new SqliteConnection($"Data Source={_dbPath}");
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode;";
        var mode = (string?)await cmd.ExecuteScalarAsync();
        Assert.Equal("wal", mode, ignoreCase: true);
    }

    [Fact]
    public async Task SimulatedConditionSource_IsDeterministic_CoversAll60Spots_AndSetsCoastalWave()
    {
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 7, 15, 0, 15, 0, TimeSpan.Zero));
        var source = new SimulatedConditionSource(fakeTime);
        var targetHour = new DateTimeOffset(2026, 7, 15, 3, 0, 0, TimeSpan.Zero);

        var run1 = await source.FetchAsync(targetHour);
        var run2 = await source.FetchAsync(targetHour);

        Assert.Equal(60, run1.Count);
        Assert.Equal(run1, run2);

        var busan = run1.Single(static s => s.SpotId == "busan-haeundae");
        var bukhansan = run1.Single(static s => s.SpotId == "seoul-bukhansan");
        Assert.NotNull(busan.WaveM);
        Assert.Null(bukhansan.WaveM);
        Assert.NotNull(bukhansan.Sunset);
        Assert.Equal(fakeTime.GetUtcNow(), busan.FetchedAt);
    }

    [Theory]
    [InlineData(2026, 5, 10, 0, 10, 0, 15)]
    [InlineData(2026, 5, 10, 0, 15, 1, 15)]
    [InlineData(2026, 5, 10, 0, 42, 1, 15)]
    public void SnapshotCollector_GetNextRunUtc_TargetsMinute15(
        int year, int month, int day, int hour, int minute, int expectedHour, int expectedMinute)
    {
        var now = new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.Zero);
        var next = SnapshotCollector.GetNextRunUtc(now);

        Assert.Equal(expectedHour, next.Hour);
        Assert.Equal(expectedMinute, next.Minute);
        Assert.Equal(0, next.Second);
        Assert.True(next > now);
    }

    [Fact]
    public async Task SnapshotCollector_RunOnceAsync_Upserts49Hours_AndPreservesPreviousSnapshotOnFailure()
    {
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 5, 10, 0, 15, 0, TimeSpan.Zero));
        var store = new SqliteSnapshotStore(_dbPath);
        await store.EnsureInitializedAsync();

        var fakeSource = new SwitchableConditionSource(fakeTime);
        var collector = new SnapshotCollector(fakeSource, store, fakeTime, NullLogger<SnapshotCollector>.Instance);

        await collector.RunOnceAsync();

        var hour0 = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero);
        var hour48 = hour0.AddHours(48);
        var first = await store.GetAsync("seoul-bukhansan", hour0);
        var last = await store.GetAsync("seoul-bukhansan", hour48);
        Assert.NotNull(first);
        Assert.NotNull(last);
        Assert.Equal(hour48, last.TargetTime);
        Assert.Equal(3.5, first.WindMs);

        // Advance time by 4 hours and fail source (e.g., 429 Too Many Requests)
        fakeTime.Advance(TimeSpan.FromHours(4));
        fakeSource.ShouldFail = true;

        await collector.RunOnceAsync();

        // Previous snapshot must remain intact (now stale relative to fakeTime)
        var preserved = await store.GetAsync("seoul-bukhansan", hour0);
        Assert.NotNull(preserved);
        Assert.Equal(3.5, preserved.WindMs);
        Assert.Equal(new DateTimeOffset(2026, 5, 10, 0, 15, 0, TimeSpan.Zero), preserved.FetchedAt);
        // Should not retry endlessly on 429 failure
        Assert.Equal(1, fakeSource.FailureCalls);
    }

    private sealed class SwitchableConditionSource(TimeProvider timeProvider) : IConditionSource
    {
        public bool ShouldFail { get; set; }
        public int FailureCalls { get; private set; }

        public Task<IReadOnlyList<ConditionSnapshot>> FetchAsync(DateTimeOffset hour, CancellationToken ct = default)
        {
            if (ShouldFail)
            {
                FailureCalls++;
                throw new HttpRequestException("429 Too Many Requests", null, System.Net.HttpStatusCode.TooManyRequests);
            }

            IReadOnlyList<ConditionSnapshot> list =
            [
                new ConditionSnapshot("seoul-bukhansan", hour, timeProvider.GetUtcNow(), 3.5, null, 0.0, 15.0, 30, 19.0, false, hour.AddHours(10))
            ];
            return Task.FromResult(list);
        }
    }
}
