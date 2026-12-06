using System.Text;
using OutdoorGoNoGo.App.Components;
using OutdoorGoNoGo.App.Data;
using OutdoorGoNoGo.App.Data.PublicApi;
using OutdoorGoNoGo.App.Domain;
using OutdoorGoNoGo.App.Push;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(static options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default);
});

builder.Services.AddRazorComponents();
builder.Services.AddSingleton(TimeProvider.System);

var dbPath = builder.Configuration["Storage:SqlitePath"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "data", "outdoor.db");
builder.Services.AddSingleton(_ => new SqliteSnapshotStore(dbPath));
builder.Services.AddSingleton(_ => new SqlitePushSubscriptionStore(dbPath));
builder.Services.AddSingleton(sp => new SqliteVapidKeyStore(dbPath, sp.GetRequiredService<IConfiguration>()));

var publicApiKey = builder.Configuration["PublicApi:ServiceKey"];
if (string.IsNullOrWhiteSpace(publicApiKey))
{
    builder.Services.AddSingleton<IConditionSource, SimulatedConditionSource>();
}
else
{
    var khoaKey = builder.Configuration["PublicApi:KhoaServiceKey"] ?? string.Empty;
    builder.Services.AddHttpClient("Kma", static c => c.Timeout = TimeSpan.FromSeconds(10));
    builder.Services.AddHttpClient("AirKorea", static c => c.Timeout = TimeSpan.FromSeconds(10));
    builder.Services.AddHttpClient("Khoa", static c => c.Timeout = TimeSpan.FromSeconds(10));
    builder.Services.AddHttpClient("Kfs", static c => c.Timeout = TimeSpan.FromSeconds(10));

    builder.Services.AddSingleton(sp => new KmaForecastFetcher(sp.GetRequiredService<IHttpClientFactory>().CreateClient("Kma"), publicApiKey, sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton(sp => new AirKoreaFetcher(sp.GetRequiredService<IHttpClientFactory>().CreateClient("AirKorea"), publicApiKey, sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton(sp => new KhoaOceanFetcher(sp.GetRequiredService<IHttpClientFactory>().CreateClient("Khoa"), khoaKey, sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton(sp => new KfsFireRiskFetcher(sp.GetRequiredService<IHttpClientFactory>().CreateClient("Kfs"), publicApiKey, sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton<IConditionSource, CompositePublicApiConditionSource>();
}

builder.Services.AddSingleton<PushNotificationQueue>();
builder.Services.AddSingleton<VerdictTransitionDetector>();
builder.Services.AddHttpClient<IWebPushClient, LibNetWebPushClient>(static client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});

builder.Services.AddHostedService<SnapshotCollector>();
builder.Services.AddHostedService<PushNotificationWorker>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.MapGet("/health", (TimeProvider clock) =>
    Results.Ok(new HealthStatusResponse("ok", clock.GetUtcNow())));

app.MapGet("/api/map/points", async (
    string? activity,
    string? sido,
    string? q,
    string? verdict,
    SqliteSnapshotStore snapshotStore,
    TimeProvider clock,
    CancellationToken ct) =>
{
    var act = Labels.TryParseActivity(activity, out var parsed) ? parsed : Activity.Hiking;
    var normalizedVerdict = verdict?.Trim().ToLowerInvariant();
    var nowUtc = clock.GetUtcNow();
    var nowKst = nowUtc.ToOffset(TimeSpan.FromHours(9));
    var hourUtc = new DateTimeOffset(nowUtc.UtcDateTime.Year, nowUtc.UtcDateTime.Month, nowUtc.UtcDateTime.Day, nowUtc.UtcDateTime.Hour, 0, 0, TimeSpan.Zero);

    var filteredPois = PoiCatalog.Search(q, act, sido);
    Dictionary<string, ConditionSnapshot?> cache = new(StringComparer.OrdinalIgnoreCase);
    List<MapPointDto> points = new(filteredPois.Count);

    foreach (var poi in filteredPois)
    {
        if (!cache.TryGetValue(poi.SpotId, out var snap))
        {
            snap = await snapshotStore.GetAsync(poi.SpotId, hourUtc, ct);
            cache[poi.SpotId] = snap;
        }

        var verdictSlug = "missing";
        if (snap is not null && SpotCatalog.ById.TryGetValue(poi.SpotId, out var mapped))
        {
            var (_, sunset) = SunCalc.GetSunTimesKst(poi.Lat, poi.Lon, DateOnly.FromDateTime(nowKst.Date));
            var poiSpot = mapped with { Id = poi.Id, Name = poi.Name, Lat = poi.Lat, Lon = poi.Lon, Terrain = poi.Terrain };
            var report = VerdictEngine.Evaluate(act, poiSpot, snap with { Sunset = sunset }, nowKst, nowUtc);
            verdictSlug = Labels.ToVerdictSlug(report.Verdict);
        }

        if (normalizedVerdict is "go" or "caution" or "nogo" && !string.Equals(verdictSlug, normalizedVerdict, StringComparison.Ordinal))
        {
            continue;
        }

        points.Add(new MapPointDto(
            poi.Id,
            poi.Name,
            poi.SidoName,
            poi.Lat,
            poi.Lon,
            Labels.ToTerrainLabelKo(poi.Terrain),
            Labels.ToActivityLabelKo(poi.PrimaryActivity),
            verdictSlug,
            snap?.WindMs,
            snap?.TempC,
            poi.Terrain == Terrain.Coastal ? snap?.WaveM : null,
            snap?.Pm25));
    }

    return Results.Ok(points);
});

app.MapGet("/api/push/vapid-public-key", async (SqliteVapidKeyStore vapidStore, CancellationToken ct) =>
{
    var keys = await vapidStore.GetOrCreateAsync(ct);
    return Results.Ok(new VapidPublicKeyResponse(keys.PublicKey, true));
});

app.MapPost("/api/push/subscribe", async (
    PushSubscribeRequest req,
    SqlitePushSubscriptionStore subStore,
    SqliteSnapshotStore snapshotStore,
    TimeProvider clock,
    CancellationToken ct) =>
{
    var backingSpotId = PoiCatalog.ById.TryGetValue(req.SpotId, out var poi) ? poi.SpotId : req.SpotId;
    if (string.IsNullOrWhiteSpace(req.Endpoint)
        || string.IsNullOrWhiteSpace(req.P256dh)
        || string.IsNullOrWhiteSpace(req.Auth)
        || !SpotCatalog.ById.TryGetValue(backingSpotId, out var spot)
        || !Labels.TryParseActivity(req.Activity, out var activity))
    {
        return Results.BadRequest();
    }

    var nowUtc = clock.GetUtcNow();
    var hourUtc = new DateTimeOffset(nowUtc.UtcDateTime.Year, nowUtc.UtcDateTime.Month, nowUtc.UtcDateTime.Day, nowUtc.UtcDateTime.Hour, 0, 0, TimeSpan.Zero);
    var snapshot = await snapshotStore.GetAsync(spot.Id, hourUtc, ct);
    Verdict? currentVerdict = snapshot is not null
        ? VerdictEngine.Evaluate(activity, spot, snapshot, nowUtc.ToOffset(TimeSpan.FromHours(9)), nowUtc).Verdict
        : null;

    await subStore.SaveAsync(
        new PushSubscriptionRecord(req.Endpoint, req.P256dh, req.Auth, spot.Id, activity, currentVerdict, nowUtc),
        ct);

    return Results.NoContent();
});

app.MapPost("/api/push/unsubscribe", async (
    PushUnsubscribeRequest req,
    SqlitePushSubscriptionStore subStore,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.Endpoint))
    {
        return Results.BadRequest();
    }

    await subStore.DeleteByEndpointAsync(req.Endpoint, ct);
    return Results.NoContent();
});

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.MapStaticAssets();
app.MapRazorComponents<App>();

app.Run();
