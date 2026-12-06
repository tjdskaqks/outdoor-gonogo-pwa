using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OutdoorGoNoGo.App.Data;
using OutdoorGoNoGo.App.Data.PublicApi;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.Tests;

public sealed class PublicApiFetchersTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"outdoor-api-test-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
        if (File.Exists(_dbPath + "-wal")) File.Delete(_dbPath + "-wal");
        if (File.Exists(_dbPath + "-shm")) File.Delete(_dbPath + "-shm");
    }

    [Theory]
    [InlineData("-9.0", -9.0)]
    [InlineData("-15.5", -15.5)]
    [InlineData("0", 0.0)]
    [InlineData("23.4", 23.4)]
    [InlineData("-999", null)]
    [InlineData("-999.0", null)]
    [InlineData("999", null)]
    [InlineData("999.0", null)]
    [InlineData("", null)]
    public void Kma_ParseNumericValue_DistinguishesSubzeroTempsFromSentinelMissing(string raw, double? expected)
    {
        var actual = KmaForecastFetcher.ParseNumericValue(raw);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task KmaFetcher_BlocksInlandWaveZero_AndDecodesEucKrResponse()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var eucKr = Encoding.GetEncoding(51949);

        const string kmaJson =
            """
            {
              "response": {
                "header": { "resultCode": "00", "resultMsg": "정상" },
                "body": {
                  "items": {
                    "item": [
                      { "category": "TMP", "fcstDate": "20260510", "fcstTime": "0900", "fcstValue": "-9.0" },
                      { "category": "WSD", "fcstDate": "20260510", "fcstTime": "0900", "fcstValue": "4.5" },
                      { "category": "PCP", "fcstDate": "20260510", "fcstTime": "0900", "fcstValue": "강수없음" },
                      { "category": "WAV", "fcstDate": "20260510", "fcstTime": "0900", "fcstValue": "0" }
                    ]
                  }
                }
              }
            }
            """;

        var handler = new StubHttpMessageHandler(_ =>
        {
            var content = new ByteArrayContent(eucKr.GetBytes(kmaJson));
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "euc-kr" };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });

        using var http = new HttpClient(handler);
        var fetcher = new KmaForecastFetcher(http, "test-key");
        var bukhansan = SpotCatalog.ById["seoul-bukhansan"]; // Mountain (inland)
        var targetUtc = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero); // 09:00 KST

        var result = await fetcher.FetchAsync([bukhansan], targetUtc);

        var ok = Assert.IsType<AgencyFetchResult<IReadOnlyDictionary<string, KmaSpotObservation>>.Ok>(result);
        var obs = ok.Data[bukhansan.Id];
        Assert.Equal(-9.0, obs.TempC);
        Assert.Equal(4.5, obs.WindMs);
        Assert.Equal(0.0, obs.PrecipMmH);
        Assert.Null(obs.CoastalWaveM); // 육상 격자 WAV=0 오진 차단
    }

    [Fact]
    public async Task AirKoreaFetcher_BatchesBy17SidoUnderQuota_AndHandlesMissingMarkers()
    {
        var callCount = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            Interlocked.Increment(ref callCount);
            const string json =
                """
                {
                  "response": {
                    "body": {
                      "items": [
                        { "stationName": "은평구", "pm25Value": "18" },
                        { "stationName": "해운대구", "pm25Value": "-" },
                        { "stationName": "영등포구", "pm25Value": "통신장애" }
                      ]
                    }
                  }
                }
                """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var fetcher = new AirKoreaFetcher(http, "test-key");

        var result = await fetcher.FetchAsync(SpotCatalog.All);

        Assert.InRange(callCount, 1, 17); // 17개 시도 x 24h = 408건/일 (< 500 한도)
        var ok = Assert.IsType<AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Ok>(result);
        Assert.Equal(18.0, ok.Data["seoul-bukhansan"]);
        Assert.Null(ok.Data["busan-haeundae"]);
        Assert.Null(ok.Data["seoul-yeouido"]);
    }

    [Fact]
    public async Task CompositeSource_IsolatesAirKorea504Failure_MergesPreviousPm25_AndMarksEstimated()
    {
        var nowUtc = new DateTimeOffset(2026, 5, 10, 0, 15, 0, TimeSpan.Zero);
        var targetUtc = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(nowUtc);

        using var store = new SqliteSnapshotStore(_dbPath);
        await store.EnsureInitializedAsync();

        // 직전 성공 스냅샷 사전 적재 (PM2.5 = 24)
        await store.UpsertAsync([
            new ConditionSnapshot("seoul-bukhansan", targetUtc.AddHours(-1), nowUtc.AddHours(-1), 2.0, null, 0.0, 24.0, 35, 15.0, false, targetUtc.AddHours(10))
        ]);

        var kmaHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"response":{"body":{"items":{"item":[{"category":"TMP","fcstDate":"20260510","fcstTime":"0900","fcstValue":"19.5"},{"category":"WSD","fcstDate":"20260510","fcstTime":"0900","fcstValue":"3.2"},{"category":"PCP","fcstDate":"20260510","fcstTime":"0900","fcstValue":"강수없음"}]}}}}""",
                Encoding.UTF8, "application/json")
        });
        var airHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.GatewayTimeout));
        var khoaHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"result":{"data":[{"wave_height":"0.7"}]}}""", Encoding.UTF8, "application/json")
        });
        var kfsHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"response":{"body":{"items":{"item":[{"meanavg":"42"}]}}}}""", Encoding.UTF8, "application/json")
        });

        using var kmaHttp = new HttpClient(kmaHandler);
        using var airHttp = new HttpClient(airHandler);
        using var khoaHttp = new HttpClient(khoaHandler);
        using var kfsHttp = new HttpClient(kfsHandler);

        var composite = new CompositePublicApiConditionSource(
            new KmaForecastFetcher(kmaHttp, "k"),
            new AirKoreaFetcher(airHttp, "k"),
            new KhoaOceanFetcher(khoaHttp, "k"),
            new KfsFireRiskFetcher(kfsHttp, "k", fakeTime),
            store,
            fakeTime,
            NullLogger<CompositePublicApiConditionSource>.Instance);

        var snapshots = await composite.FetchAsync(targetUtc);

        Assert.Equal(60, snapshots.Count);
        var bukhansan = snapshots.Single(static s => s.SpotId == "seoul-bukhansan");
        Assert.Equal(19.5, bukhansan.TempC);      // 기상청 정상 적재
        Assert.Equal(3.2, bukhansan.WindMs);      // 기상청 정상 적재
        Assert.Equal(42, bukhansan.FireRiskIndex); // 산림청 정상 적재
        Assert.Equal(24.0, bukhansan.Pm25);       // 에어코리아 504 -> 직전 SQLite 값 폴백 유지!
        Assert.True(bukhansan.IsEstimated);       // 추정 플래그 활성화!
        Assert.NotNull(bukhansan.Sunset);         // SunCalc 로컬 계산!
    }

    [Fact]
    public async Task KmaFetcher_Caches48HourResponsePerGrid_MakingOnlyOneHttpCallAcrossHours()
    {
        var httpCalls = 0;
        const string json =
            """
            {
              "response": {
                "body": {
                  "items": {
                    "item": [
                      { "category": "TMP", "fcstDate": "20260510", "fcstTime": "0900", "fcstValue": "18.0" },
                      { "category": "WSD", "fcstDate": "20260510", "fcstTime": "0900", "fcstValue": "3.1" },
                      { "category": "PCP", "fcstDate": "20260510", "fcstTime": "0900", "fcstValue": "강수없음" },
                      { "category": "TMP", "fcstDate": "20260510", "fcstTime": "1200", "fcstValue": "22.5" },
                      { "category": "WSD", "fcstDate": "20260510", "fcstTime": "1200", "fcstValue": "5.4" },
                      { "category": "PCP", "fcstDate": "20260510", "fcstTime": "1200", "fcstValue": "1.5mm" }
                    ]
                  }
                }
              }
            }
            """;

        var handler = new StubHttpMessageHandler(_ =>
        {
            Interlocked.Increment(ref httpCalls);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 5, 10, 0, 15, 0, TimeSpan.Zero));
        using var http = new HttpClient(handler);
        var fetcher = new KmaForecastFetcher(http, "test-key", fakeTime);
        var spot = SpotCatalog.ById["seoul-bukhansan"];

        var h09 = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero); // 09:00 KST
        var h12 = h09.AddHours(3);                                        // 12:00 KST

        var res1 = await fetcher.FetchAsync([spot], h09);
        var res2 = await fetcher.FetchAsync([spot], h12);

        Assert.Equal(1, httpCalls);
        var ok1 = Assert.IsType<AgencyFetchResult<IReadOnlyDictionary<string, KmaSpotObservation>>.Ok>(res1);
        var ok2 = Assert.IsType<AgencyFetchResult<IReadOnlyDictionary<string, KmaSpotObservation>>.Ok>(res2);
        Assert.Equal(18.0, ok1.Data[spot.Id].TempC);
        Assert.Equal(22.5, ok2.Data[spot.Id].TempC);
        Assert.Equal(1.5, ok2.Data[spot.Id].PrecipMmH);
    }

    [Fact]
    public async Task CompositeSource_WithoutKhoaKey_SkipsKhoaCalls_UsesKmaCoastalWave_AndIsNotEstimated()
    {
        var nowUtc = new DateTimeOffset(2026, 5, 10, 0, 15, 0, TimeSpan.Zero);
        var targetUtc = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(nowUtc);

        using var store = new SqliteSnapshotStore(_dbPath);
        await store.EnsureInitializedAsync();

        var khoaCalls = 0;
        var kmaHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"response":{"body":{"items":{"item":[{"category":"TMP","fcstDate":"20260510","fcstTime":"0900","fcstValue":"19.0"},{"category":"WSD","fcstDate":"20260510","fcstTime":"0900","fcstValue":"4.0"},{"category":"PCP","fcstDate":"20260510","fcstTime":"0900","fcstValue":"강수없음"},{"category":"WAV","fcstDate":"20260510","fcstTime":"0900","fcstValue":"1.2"}]}}}}""",
                Encoding.UTF8, "application/json")
        });
        var airHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"response":{"body":{"items":[{"stationName":"해운대구","pm25Value":"14"}]}}}""", Encoding.UTF8, "application/json")
        });
        var khoaHandler = new StubHttpMessageHandler(_ =>
        {
            Interlocked.Increment(ref khoaCalls);
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        });
        var kfsHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"response":{"body":{"items":{"item":[{"meanavg":"35"}]}}}}""", Encoding.UTF8, "application/json")
        });

        using var kmaHttp = new HttpClient(kmaHandler);
        using var airHttp = new HttpClient(airHandler);
        using var khoaHttp = new HttpClient(khoaHandler);
        using var kfsHttp = new HttpClient(kfsHandler);

        var composite = new CompositePublicApiConditionSource(
            new KmaForecastFetcher(kmaHttp, "k", fakeTime),
            new AirKoreaFetcher(airHttp, "k", fakeTime),
            new KhoaOceanFetcher(khoaHttp, string.Empty, fakeTime), // 바다누리 키 미설정
            new KfsFireRiskFetcher(kfsHttp, "k", fakeTime),
            store,
            fakeTime,
            NullLogger<CompositePublicApiConditionSource>.Instance);

        var snapshots = await composite.FetchAsync(targetUtc);

        Assert.Equal(0, khoaCalls);
        var busan = snapshots.Single(static s => s.SpotId == "busan-haeundae");
        Assert.Equal(1.2, busan.WaveM);
        Assert.False(busan.IsEstimated);
    }

    [Theory]
    [InlineData("abc+123/==", "abc%2B123%2F%3D%3D")]
    [InlineData("abc%2B123%2F%3D%3D", "abc%2B123%2F%3D%3D")]
    public void PublicApiKeyNormalizer_AvoidsDoubleEncodingForEncodedKeys(string input, string expected)
    {
        Assert.Equal(expected, PublicApiKeyNormalizer.NormalizeForQuery(input));
    }

    [Fact]
    public async Task KmaFetcher_AppliesFailureCooldown_AvoidingRepeated403SpamAcrossHours()
    {
        var calls = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            Interlocked.Increment(ref calls);
            return new HttpResponseMessage(HttpStatusCode.Forbidden);
        });

        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 5, 10, 0, 15, 0, TimeSpan.Zero));
        using var http = new HttpClient(handler);
        var fetcher = new KmaForecastFetcher(http, "k", fakeTime);
        var spot = SpotCatalog.ById["seoul-bukhansan"];

        await fetcher.FetchAsync([spot], new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero));
        await fetcher.FetchAsync([spot], new DateTimeOffset(2026, 5, 10, 1, 0, 0, TimeSpan.Zero));

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task KfsFetcher_UsesCapitalServiceKeyV2Endpoint_AndMapsBySidoName()
    {
        string? capturedUri = null;
        const string json =
            """
            {
              "response": {
                "header": { "resultCode": "00", "resultMsg": "NORMAL SERVICE." },
                "body": {
                  "items": {
                    "item": [
                      { "doname": "부산광역시", "meanavg": 18 },
                      { "doname": "강원특별자치도", "meanavg": 52 },
                      { "doname": "충청북도", "meanavg": 41 }
                    ]
                  }
                }
              }
            }
            """;

        var handler = new StubHttpMessageHandler(req =>
        {
            capturedUri = req.RequestUri?.ToString();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        using var http = new HttpClient(handler);
        var fetcher = new KfsFireRiskFetcher(http, "my-key", fakeTime);

        var result = await fetcher.FetchAsync(SpotCatalog.All);

        Assert.NotNull(capturedUri);
        Assert.Contains("/forestPointV2/forestPointListSidoSearchV2?ServiceKey=my-key", capturedUri, StringComparison.Ordinal);

        var ok = Assert.IsType<AgencyFetchResult<IReadOnlyDictionary<string, int?>>.Ok>(result);
        Assert.Equal(18, ok.Data["busan-haeundae"]);
        Assert.Equal(52, ok.Data["gangwon-seoraksan"]);
        Assert.Equal(41, ok.Data["chungbuk-songnisan"]);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
