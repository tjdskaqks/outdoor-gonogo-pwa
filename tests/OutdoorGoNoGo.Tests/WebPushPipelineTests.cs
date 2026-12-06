using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OutdoorGoNoGo.App.Data;
using OutdoorGoNoGo.App.Domain;
using OutdoorGoNoGo.App.Push;

namespace OutdoorGoNoGo.Tests;

public sealed class WebPushPipelineTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"outdoor-push-test-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
        if (File.Exists(_dbPath + "-wal")) File.Delete(_dbPath + "-wal");
        if (File.Exists(_dbPath + "-shm")) File.Delete(_dbPath + "-shm");
    }

    [Fact]
    public async Task SqlitePushSubscriptionStore_SavesListsUpdatesAndDeletes()
    {
        using var store = new SqlitePushSubscriptionStore(_dbPath);
        await store.EnsureInitializedAsync();

        var sub = new PushSubscriptionRecord(
            "https://push.example/sub1",
            "p256dh-key",
            "auth-key",
            "seoul-bukhansan",
            Activity.Hiking,
            Verdict.NoGo,
            new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero));

        await store.SaveAsync(sub);
        var all = await store.GetAllAsync();
        Assert.Single(all);
        Assert.Equal(Verdict.NoGo, all[0].LastVerdict);

        await store.UpdateLastVerdictAsync(sub.Endpoint, Verdict.Go);
        var updated = await store.GetAllAsync();
        Assert.Equal(Verdict.Go, updated[0].LastVerdict);

        await store.DeleteByEndpointAsync(sub.Endpoint);
        Assert.Empty(await store.GetAllAsync());
    }

    [Fact]
    public async Task VerdictTransitionDetector_EnqueuesOnlyOnNoGoAndGoTransitions()
    {
        var nowUtc = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero); // 09:00 KST
        var fakeTime = new FakeTimeProvider(nowUtc);

        using var snapshotStore = new SqliteSnapshotStore(_dbPath);
        using var subStore = new SqlitePushSubscriptionStore(_dbPath);
        await snapshotStore.EnsureInitializedAsync();
        await subStore.EnsureInitializedAsync();

        // Snapshot produces Go for seoul-yeouido Running
        await snapshotStore.UpsertAsync([
            new ConditionSnapshot("seoul-yeouido", nowUtc, nowUtc, 2.0, null, 0.0, 12.0, 20, 18.0, false, nowUtc.AddHours(10))
        ]);

        // Sub1: NoGo -> Go (MUST enqueue)
        await subStore.SaveAsync(new PushSubscriptionRecord("https://push.example/nogo-to-go", "k1", "a1", "seoul-yeouido", Activity.Running, Verdict.NoGo, nowUtc));
        // Sub2: Go -> Go (must NOT enqueue)
        await subStore.SaveAsync(new PushSubscriptionRecord("https://push.example/same-go", "k2", "a2", "seoul-yeouido", Activity.Running, Verdict.Go, nowUtc));
        // Sub3: Caution -> Go (must NOT enqueue, only NoGo <-> Go)
        await subStore.SaveAsync(new PushSubscriptionRecord("https://push.example/caution-to-go", "k3", "a3", "seoul-yeouido", Activity.Running, Verdict.Caution, nowUtc));

        var queue = new PushNotificationQueue();
        var detector = new VerdictTransitionDetector(subStore, snapshotStore, queue, fakeTime);

        var enqueued = await detector.DetectAndEnqueueAsync();

        Assert.Equal(1, enqueued);
        Assert.True(queue.Reader.TryRead(out var job));
        Assert.Equal("https://push.example/nogo-to-go", job.Subscription.Endpoint);
        Assert.Equal(Verdict.NoGo, job.PreviousVerdict);
        Assert.Equal(Verdict.Go, job.CurrentVerdict);
    }

    [Fact]
    public async Task PushNotificationWorker_SendsValidJob_AndDeletesSubscriptionOn410Gone()
    {
        using var subStore = new SqlitePushSubscriptionStore(_dbPath);
        await subStore.EnsureInitializedAsync();

        var nowUtc = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero);
        var activeSub = new PushSubscriptionRecord("https://push.example/active", "k1", "a1", "seoul-yeouido", Activity.Running, Verdict.NoGo, nowUtc);
        var goneSub = new PushSubscriptionRecord("https://push.example/gone", "k2", "a2", "seoul-yeouido", Activity.Running, Verdict.NoGo, nowUtc);
        await subStore.SaveAsync(activeSub);
        await subStore.SaveAsync(goneSub);

        var queue = new PushNotificationQueue();
        var fakeClient = new FakeWebPushClient(endpoint => endpoint.EndsWith("/gone", StringComparison.Ordinal) ? PushSendResult.Gone : PushSendResult.Sent);
        var worker = new PushNotificationWorker(queue, fakeClient, subStore, NullLogger<PushNotificationWorker>.Instance);

        await worker.ProcessOneAsync(new PushAlertJob(activeSub, Verdict.NoGo, Verdict.Go, "출발 가능 전환", "여의도 한강공원 러닝 GO", "/v/seoul-yeouido/running/now"));
        await worker.ProcessOneAsync(new PushAlertJob(goneSub, Verdict.NoGo, Verdict.Go, "출발 가능 전환", "여의도 한강공원 러닝 GO", "/v/seoul-yeouido/running/now"));

        Assert.Equal(2, fakeClient.SentEndpoints.Count);
        var remaining = await subStore.GetAllAsync();
        Assert.Single(remaining);
        Assert.Equal(activeSub.Endpoint, remaining[0].Endpoint);
    }

    [Fact]
    public async Task SqliteVapidKeyStore_AutoGeneratesAndPersistsValidP256VapidKeys()
    {
        var emptyConfig = new ConfigurationBuilder().Build();
        using var keyStore = new SqliteVapidKeyStore(_dbPath, emptyConfig);

        var first = await keyStore.GetOrCreateAsync();
        var second = await keyStore.GetOrCreateAsync();

        Assert.Equal(first, second);
        Assert.False(string.IsNullOrWhiteSpace(first.PublicKey));
        Assert.False(string.IsNullOrWhiteSpace(first.PrivateKey));

        var pubBytes = DecodeBase64Url(first.PublicKey);
        var privBytes = DecodeBase64Url(first.PrivateKey);
        Assert.Equal(65, pubBytes.Length);
        Assert.Equal(0x04, pubBytes[0]);
        Assert.Equal(32, privBytes.Length);

        // Must be directly usable by Lib.Net.Http.WebPush VapidAuthentication
        var auth = new VapidAuthentication(first.PublicKey, first.PrivateKey) { Subject = first.Subject };
        Assert.Equal(first.PublicKey, auth.PublicKey);
    }

    private static byte[] DecodeBase64Url(string input)
    {
        var padded = input.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch
        {
            2 => "==",
            3 => "=",
            _ => ""
        };
        return Convert.FromBase64String(padded);
    }

    private sealed class FakeWebPushClient(Func<string, PushSendResult> handler) : IWebPushClient
    {
        public List<string> SentEndpoints { get; } = [];

        public Task<PushSendResult> SendAsync(PushSubscriptionRecord subscription, string payloadJson, CancellationToken ct = default)
        {
            SentEndpoints.Add(subscription.Endpoint);
            return Task.FromResult(handler(subscription.Endpoint));
        }
    }
}
